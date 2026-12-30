using System.Diagnostics;
using System.IO;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

[Collection("Trace listeners")]
public sealed class UnitOfWorkPhaseTests
{
    [Fact]
    public async Task Rollback_clean_on_read_only_transaction_does_not_poison_unit_of_work()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        await transaction.RollbackCleanAsync();
        await transaction.DisposeAsync();

        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);

        await unitOfWork.SaveChangesAsync();
        await using var next = await unitOfWork.BeginTransactionAsync();
        await next.CommitAsync();
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(10L)]
    public async Task TryCommitBeforeAsync_aborts_before_provider_commit_when_clock_reaches_or_exceeds_expiry_during_final_flush(
        long extraTicksPastExpiry
    )
    {
        var clock = new ControllableTimeProvider(
            new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)
        );
        var expiresAt = clock.GetUtcNow().AddMinutes(30);
        var session = new RecordingSession();
        session.OnFlush = _ =>
            clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromTicks(extraTicksPastExpiry));
        var unitOfWork = new EfUnitOfWork(session, clock);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var committed = await transaction.TryCommitBeforeAsync(expiresAt, clock);

        Assert.False(committed);
        Assert.Equal(new[] { "begin", "flush", "rollback", "transaction-dispose" }, session.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task TryCommitBeforeAsync_commits_when_clock_remains_before_expiry_after_final_flush()
    {
        var clock = new ControllableTimeProvider(
            new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)
        );
        var expiresAt = clock.GetUtcNow().AddMinutes(30);
        var session = new RecordingSession();
        session.OnFlush = _ => clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromTicks(10L));
        var unitOfWork = new EfUnitOfWork(session, clock);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var committed = await transaction.TryCommitBeforeAsync(expiresAt, clock);

        Assert.True(committed);
        Assert.Equal(new[] { "begin", "flush", "commit", "transaction-dispose" }, session.Events);
        await unitOfWork.SaveChangesAsync();
    }

    [Fact]
    public async Task Rollback_clean_fails_and_poisons_when_changes_are_pending()
    {
        var session = new RecordingSession { HasPendingChanges = true };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Rollback_clean_fails_and_poisons_after_a_flush_inside_the_transaction()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        await unitOfWork.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Rollback_clean_fails_and_poisons_after_query_fault()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        session.HasQueryFault = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
    }

    [Fact]
    public async Task Rollback_clean_rollback_failure_poisons_unit_of_work()
    {
        var failure = new IOException("rollback failed");
        var session = new RecordingSession { RollbackFailure = failure };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var actual = await Assert.ThrowsAsync<IOException>(() => transaction.RollbackCleanAsync());

        Assert.Same(failure, actual);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Rollback_clean_inspection_failure_cleans_up_immediately_poisons_and_skips_disposal_retry()
    {
        var failure = new InvalidOperationException("change tracker inspection failed");
        var session = new RecordingSession { HasPendingChangesFailure = failure };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transaction.RollbackCleanAsync()
        );

        Assert.Same(failure, actual);
        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);

        await transaction.DisposeAsync();
        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        await unitOfWork.DisposeAsync();
        Assert.Equal(
            new[] { "begin", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
    }

    [Fact]
    public async Task Rollback_clean_inspection_failure_preserves_primary_exception_identity_on_secondary_cleanup_failures()
    {
        var primary = new InvalidOperationException("change tracker inspection failed");
        var rollbackFailure = new IOException("rollback failed");
        var disposalFailure = new IOException("transaction dispose failed");
        var session = new RecordingSession
        {
            HasPendingChangesFailure = primary,
            RollbackFailure = rollbackFailure,
            TransactionDisposeFailure = disposalFailure,
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transaction.RollbackCleanAsync()
        );

        Assert.Same(primary, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]
        );
        Assert.Collection(
            cleanupFailures,
            failure => Assert.Same(rollbackFailure, failure),
            failure => Assert.Same(disposalFailure, failure)
        );
        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);

        await transaction.DisposeAsync();
        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        await unitOfWork.DisposeAsync();
        Assert.Equal(
            new[] { "begin", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
    }

    [Fact]
    public async Task Direct_saves_can_repeat_without_an_explicit_transaction()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        await unitOfWork.SaveChangesAsync();
        await unitOfWork.SaveChangesAsync();

        Assert.Equal(new[] { "flush", "flush" }, session.Events);
    }

    [Fact]
    public async Task Explicit_transaction_flushes_then_final_saves_commits_and_can_be_reused()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        await using (var transaction = await unitOfWork.BeginTransactionAsync())
        {
            await unitOfWork.SaveChangesAsync();
            session.Events.Add("between-saves");
            await transaction.CommitAsync();
        }

        await unitOfWork.SaveChangesAsync();

        Assert.Equal(
            new[]
            {
                "begin",
                "flush",
                "between-saves",
                "flush",
                "commit",
                "transaction-dispose",
                "flush",
            },
            session.Events
        );
    }

    [Fact]
    public async Task Uncommitted_transaction_disposal_rolls_back_and_poisons_unit_of_work()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        await transaction.DisposeAsync();

        Assert.Equal(new[] { "begin", "rollback", "transaction-dispose" }, session.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
    }

    [Fact]
    public async Task Caught_direct_save_failure_prevents_commit()
    {
        var failure = new IOException("save failed");
        var session = new RecordingSession { FlushFailureAt = 1, FlushFailure = failure };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        Assert.Same(
            failure,
            await Assert.ThrowsAsync<IOException>(() => unitOfWork.SaveChangesAsync())
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());

        Assert.Equal(new[] { "begin", "flush", "rollback", "transaction-dispose" }, session.Events);
    }

    [Fact]
    public async Task Direct_final_save_failure_cleans_once_and_preserves_primary_and_secondary_failures()
    {
        var primary = new IOException("final save failed");
        var rollbackFailure = new IOException("rollback failed");
        var disposalFailure = new IOException("transaction dispose failed");
        var session = new RecordingSession
        {
            FlushFailureAt = 1,
            FlushFailure = primary,
            RollbackFailure = rollbackFailure,
            TransactionDisposeFailure = disposalFailure,
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var actual = await Assert.ThrowsAsync<IOException>(() => transaction.CommitAsync());

        Assert.Same(primary, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data["PersistenceCleanupFailure"]
        );
        Assert.Collection(
            cleanupFailures,
            failure => Assert.Same(rollbackFailure, failure),
            failure => Assert.Same(disposalFailure, failure)
        );
        Assert.Equal(new[] { "begin", "flush", "rollback", "transaction-dispose" }, session.Events);
    }

    [Fact]
    public async Task Concurrent_direct_operations_are_rejected()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new RecordingSession { FlushEntered = entered, FlushGate = release.Task };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var save = unitOfWork.SaveChangesAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        release.SetResult();
        await save;
    }

    [Fact]
    public async Task Nested_transaction_is_rejected()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
        await transaction.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
    }

    [Fact]
    public async Task Forgotten_handle_rolls_back_when_unit_of_work_is_disposed()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        await unitOfWork.BeginTransactionAsync();

        await unitOfWork.DisposeAsync();

        Assert.Equal(
            new[] { "begin", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
        await unitOfWork.DisposeAsync();
    }

    [Fact]
    public async Task Confirmed_commit_with_transaction_disposal_fault_returns_success_and_poisons_reuse()
    {
        var session = new RecordingSession
        {
            TransactionDisposeFailure = new IOException("dispose failed"),
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();

        await transaction.CommitAsync();

        Assert.Contains("commit", session.Events);
        Assert.Equal(1, session.Events.Count(value => value == "transaction-dispose"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Cancellation_before_direct_commit_starts_rolls_back()
    {
        using var cancellation = new CancellationTokenSource();
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            transaction.CommitAsync(cancellation.Token)
        );

        Assert.Contains("rollback", session.Events);
        Assert.DoesNotContain("commit", session.Events);
    }

    [Fact]
    public async Task Reused_transaction_handle_and_disposed_unit_of_work_are_rejected()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var transaction = await unitOfWork.BeginTransactionAsync();
        await transaction.CommitAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await unitOfWork.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task Implicit_disposal_reports_cleanup_faults_without_throwing_and_invalidates_uow()
    {
        using var writer = new StringWriter();
        using var listener = new TextWriterTraceListener(writer);
        Trace.Listeners.Add(listener);
        try
        {
            var session = new RecordingSession
            {
                RollbackFailure = new IOException("rollback failed"),
                TransactionDisposeFailure = new IOException("transaction disposal failed"),
                DisposeFailure = new IOException("session disposal failed"),
            };
            var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
            await unitOfWork.BeginTransactionAsync();

            await unitOfWork.DisposeAsync();
            listener.Flush();

            Assert.Contains("IOException", writer.ToString());
            await Assert.ThrowsAsync<ObjectDisposedException>(() => unitOfWork.SaveChangesAsync());
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    [Fact]
    public async Task Execute_flushes_callback_work_then_commits()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var result = await unitOfWork.ExecuteAsync(
            async (scope, cancellationToken) =>
            {
                session.Events.Add("callback-start");
                await scope.FlushAsync(cancellationToken);
                session.Events.Add("callback-end");
                return 42;
            }
        );

        Assert.Equal(42, result);
        Assert.Equal(
            new[]
            {
                "begin",
                "callback-start",
                "flush",
                "callback-end",
                "flush",
                "commit",
                "transaction-dispose",
                "dispose",
            },
            session.Events
        );
    }

    [Fact]
    public async Task Nested_execution_is_rejected_and_scope_expires_after_callback()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        IUnitOfWorkScope? savedScope = null;

        await unitOfWork.ExecuteAsync(
            async (scope, cancellationToken) =>
            {
                savedScope = scope;
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    unitOfWork.ExecuteAsync((_, _) => Task.FromResult(0), cancellationToken)
                );
                return 0;
            }
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() => savedScope!.FlushAsync());
        Assert.Equal(1, session.Events.Count(value => value == "begin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );
    }

    [Fact]
    public async Task Callback_adapter_rejects_overlapping_flushes()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new RecordingSession { FlushEntered = entered, FlushGate = release.Task };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var execution = unitOfWork.ExecuteAsync(
            async (scope, token) =>
            {
                var firstFlush = scope.FlushAsync(token);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
                await Assert.ThrowsAsync<InvalidOperationException>(() => scope.FlushAsync(token));
                release.SetResult();
                await firstFlush;
                return 1;
            }
        );

        Assert.Equal(1, await execution);
    }

    [Fact]
    public async Task Cancellation_after_commit_begins_does_not_change_confirmed_success()
    {
        using var cancellation = new CancellationTokenSource();
        var session = new RecordingSession { AfterCommit = cancellation.Cancel };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var result = await unitOfWork.ExecuteAsync(
            (_, _) => Task.FromResult(73),
            cancellation.Token
        );

        Assert.Equal(73, result);
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Contains("commit", session.Events);
    }

    [Fact]
    public async Task Cancellation_after_callback_flush_rolls_back_without_commit()
    {
        using var cancellation = new CancellationTokenSource();
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            unitOfWork.ExecuteAsync(
                async (scope, token) =>
                {
                    await scope.FlushAsync(token);
                    cancellation.Cancel();
                    return 1;
                },
                cancellation.Token
            )
        );

        Assert.Contains("rollback", session.Events);
        Assert.DoesNotContain("commit", session.Events);
        Assert.Equal("dispose", session.Events[^1]);
        Assert.False(session.RollbackToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Callback_unknown_outcome_exception_is_still_rolled_back_before_commit()
    {
        var original = new CommitOutcomeUnknownException(new IOException("callback source"));
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        IUnitOfWorkScope? saved = null;

        var actual = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            unitOfWork.ExecuteAsync<int>(
                (scope, _) =>
                {
                    saved = scope;
                    throw original;
                }
            )
        );

        Assert.Same(original, actual);
        Assert.Equal(
            new[] { "begin", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => saved!.FlushAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );
    }

    [Fact]
    public async Task Caught_flush_failure_poisons_scope_and_rolls_back_first_flush()
    {
        var original = new IOException("second flush failed");
        var session = new RecordingSession { FlushFailureAt = 2, FlushFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        IUnitOfWorkScope? saved = null;

        var actual = await Assert.ThrowsAsync<IOException>(() =>
            unitOfWork.ExecuteAsync(
                async (scope, token) =>
                {
                    saved = scope;
                    await scope.FlushAsync(token);
                    await Assert.ThrowsAsync<IOException>(() => scope.FlushAsync(token));
                    return 17;
                }
            )
        );

        Assert.Same(original, actual);
        Assert.Equal(
            new[] { "begin", "flush", "flush", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => saved!.FlushAsync());
    }

    [Fact]
    public async Task Callback_unknown_outcome_from_final_flush_is_precommit_and_cleaned_up()
    {
        var original = new CommitOutcomeUnknownException(new IOException("flush source"));
        var session = new RecordingSession { FlushFailureAt = 1, FlushFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );

        Assert.Same(original, actual);
        Assert.Equal(
            new[] { "begin", "flush", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
    }

    [Fact]
    public async Task Begin_failure_is_rolled_back_and_disposed_without_losing_failure()
    {
        var original = new IOException("begin failed");
        var session = new RecordingSession { BeginFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<IOException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );

        Assert.Same(original, actual);
        Assert.Equal(
            new[] { "begin", "rollback", "transaction-dispose", "dispose" },
            session.Events
        );
    }

    [Fact]
    public async Task Execute_waits_for_async_commit_and_caller_cancellation_does_not_cancel_commit()
    {
        using var callerCancellation = new CancellationTokenSource();
        var commitEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var session = new RecordingSession
        {
            CommitEntered = commitEntered,
            CommitGate = releaseCommit.Task,
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var operation = unitOfWork.ExecuteAsync(
            (_, _) => Task.FromResult(29),
            callerCancellation.Token
        );

        await commitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(operation.IsCompleted);
        callerCancellation.Cancel();
        Assert.False(session.CommitToken.IsCancellationRequested);
        releaseCommit.SetResult();

        Assert.Equal(29, await operation);
        Assert.Contains("commit", session.Events);
    }

    [Fact]
    public async Task Confirmed_commit_survives_disposal_failure()
    {
        var session = new RecordingSession { DisposeFailure = new IOException("dispose failed") };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var result = await unitOfWork.ExecuteAsync((_, _) => Task.FromResult(31));

        Assert.Equal(31, result);
        Assert.Contains("commit", session.Events);
        Assert.Equal("dispose", session.Events[^1]);
    }

    [Fact]
    public async Task Commit_response_loss_is_reported_as_unknown_outcome()
    {
        var session = new RecordingSession { CommitFailure = new IOException("socket closed") };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1))
        );

        Assert.IsType<IOException>(exception.InnerException);
        Assert.Contains("commit", session.Events);
        Assert.DoesNotContain("rollback", session.Events);
    }

    [Fact]
    public async Task Rollback_and_dispose_failures_do_not_mask_callback_failure()
    {
        var original = new InvalidOperationException("callback failed");
        var session = new RecordingSession
        {
            RollbackFailure = new IOException("rollback failed"),
            DisposeFailure = new IOException("dispose failed"),
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync<int>((_, _) => throw original)
        );

        Assert.Same(original, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(
            actual.Data["PersistenceCleanupFailure"]
        );
        Assert.Equal(2, cleanupFailures.Count);
        Assert.All(cleanupFailures, exception => Assert.IsType<IOException>(exception));
        Assert.Contains("rollback", session.Events);
        Assert.Equal("dispose", session.Events[^1]);
    }

    [Fact]
    public async Task Throwing_diagnostic_sink_cannot_replace_confirmed_commit_success()
    {
        var (listener, cleanup) = InstallThrowingTraceListener();
        try
        {
            var session = new RecordingSession
            {
                TransactionDisposeFailure = new IOException("session transaction disposal failed"),
            };
            var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

            var result = await unitOfWork.ExecuteAsync(
                (_, _) => Task.FromResult("committed-success")
            );

            Assert.Equal("committed-success", result);
            Assert.Contains("commit", session.Events);
            Assert.DoesNotContain("rollback", session.Events);
            Assert.Contains("transaction-dispose", session.Events);
            Assert.Equal(
                new[] { "begin", "flush", "commit", "transaction-dispose", "dispose" },
                session.Events
            );
            Assert.Equal(1, listener.Invocations);

            await unitOfWork.DisposeAsync();
            Assert.Contains("dispose", session.Events);

            Assert.True(
                listener.Invocations > 0,
                "Throwing trace listener must have been invoked."
            );
        }
        finally
        {
            cleanup();
        }
    }

    [Fact]
    public async Task Throwing_diagnostic_sink_cannot_replace_escaping_body_failure()
    {
        var (listener, cleanup) = InstallThrowingTraceListener();
        try
        {
            var bodyFailure = new InvalidOperationException("body failed");
            var rollbackFailure = new IOException("rollback failed");
            var txDisposeFailure = new IOException("transaction dispose failed");
            var sessionDisposeFailure = new IOException("session dispose failed");

            var session = new RecordingSession
            {
                RollbackFailure = rollbackFailure,
                TransactionDisposeFailure = txDisposeFailure,
                DisposeFailure = sessionDisposeFailure,
            };
            var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

            var actual = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using (unitOfWork)
                {
                    await using (var tx = await unitOfWork.BeginTransactionAsync())
                    {
                        throw bodyFailure;
                    }
                }
            });

            Assert.Same(bodyFailure, actual);
            Assert.Contains("begin", session.Events);
            Assert.Contains("rollback", session.Events);
            Assert.Contains("transaction-dispose", session.Events);
            Assert.Contains("dispose", session.Events);
            Assert.Equal(
                new[] { "begin", "rollback", "transaction-dispose", "dispose" },
                session.Events
            );
            Assert.Equal(3, listener.Invocations);
        }
        finally
        {
            cleanup();
        }
    }

    [Fact]
    public async Task Throwing_diagnostic_sink_cannot_skip_remaining_cleanup()
    {
        var (listener, cleanup) = InstallThrowingTraceListener();
        try
        {
            var session = new RecordingSession
            {
                RollbackFailure = new IOException("rollback failed"),
                TransactionDisposeFailure = new IOException("transaction dispose failed"),
                DisposeFailure = new IOException("session dispose failed"),
            };
            var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
            var transaction = await unitOfWork.BeginTransactionAsync();

            await unitOfWork.DisposeAsync();

            Assert.Equal(
                new[] { "begin", "rollback", "transaction-dispose", "dispose" },
                session.Events
            );

            var eventCount = session.Events.Count;
            await unitOfWork.DisposeAsync();
            Assert.Equal(eventCount, session.Events.Count);

            await Assert.ThrowsAsync<ObjectDisposedException>(() => unitOfWork.SaveChangesAsync());
            await Assert.ThrowsAsync<ObjectDisposedException>(() =>
                unitOfWork.BeginTransactionAsync()
            );

            Assert.Equal(3, listener.Invocations);
        }
        finally
        {
            cleanup();
        }
    }

    [Fact]
    public async Task CommitAsync_enforces_20s_timeout_when_session_ignores_cancellation_token()
    {
        var commitEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var neverCompletingCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var session = new RecordingSession
        {
            CommitEntered = commitEntered,
            CommitGate = neverCompletingCommit.Task,
            IgnoreCommitCancellation = true,
        };
        var clock = new ControllableTimeProvider(
            new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero)
        );
        var unitOfWork = new EfUnitOfWork(session, clock);
        var transaction = await unitOfWork.BeginTransactionAsync();

        var commitTask = transaction.CommitAsync();
        await commitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(19));
        Assert.False(commitTask.IsCompleted);

        clock.Advance(TimeSpan.FromSeconds(2));

        var ex = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            commitTask.WaitAsync(TimeSpan.FromSeconds(2))
        );
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);
        Assert.DoesNotContain("transaction-dispose", session.Events);
        Assert.DoesNotContain("rollback", session.Events);
        Assert.Single(session.Events, e => e == "commit");
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.CommitAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.RollbackCleanAsync());

        neverCompletingCommit.TrySetResult();
    }

    private static (ThrowingTraceListener Listener, Action Cleanup) InstallThrowingTraceListener()
    {
        var originalListeners = new TraceListener[Trace.Listeners.Count];
        Trace.Listeners.CopyTo(originalListeners, 0);
        var originalAutoFlush = Trace.AutoFlush;

        var throwingListener = new ThrowingTraceListener();
        Trace.Listeners.Add(throwingListener);

        return (
            throwingListener,
            () =>
            {
                Trace.Listeners.Clear();
                Trace.Listeners.AddRange(originalListeners);
                Trace.AutoFlush = originalAutoFlush;
            }
        );
    }

    private sealed class ThrowingTraceListener : TraceListener
    {
        public int Invocations { get; private set; }

        public override void Write(string? message)
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: Write failure");
        }

        public override void WriteLine(string? message)
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: WriteLine failure");
        }

        public override void TraceEvent(
            TraceEventCache? eventCache,
            string source,
            TraceEventType eventType,
            int id,
            string? message
        )
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: TraceEvent failure");
        }

        public override void TraceEvent(
            TraceEventCache? eventCache,
            string source,
            TraceEventType eventType,
            int id,
            string? format,
            params object?[]? args
        )
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: TraceEvent failure");
        }

        public override void Fail(string? message)
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: Fail failure");
        }

        public override void Fail(string? message, string? detailMessage)
        {
            Invocations++;
            throw new InvalidOperationException("ThrowingTraceListener: Fail failure");
        }
    }

    private sealed class RecordingSession : IUnitOfWorkSession
    {
        private bool hasPendingChanges;

        public bool HasQueryFault { get; set; }

        public Exception? HasPendingChangesFailure { get; init; }

        public bool HasPendingChanges
        {
            get
            {
                if (HasPendingChangesFailure is not null)
                {
                    throw HasPendingChangesFailure;
                }

                return this.hasPendingChanges;
            }
            set => this.hasPendingChanges = value;
        }

        public IQueryable<T> GetTable<T>()
            where T : class => Array.Empty<T>().AsQueryable();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public List<string> Events { get; } = [];
        public Exception? CommitFailure { get; init; }
        public Exception? RollbackFailure { get; init; }
        public Exception? DisposeFailure { get; init; }
        public Exception? BeginFailure { get; init; }
        public Exception? FlushFailure { get; init; }
        public Exception? TransactionDisposeFailure { get; init; }
        public int? FlushFailureAt { get; init; }
        public Action? AfterCommit { get; init; }
        public TaskCompletionSource? CommitEntered { get; init; }
        public Task? CommitGate { get; init; }
        public bool IgnoreCommitCancellation { get; init; }
        public TaskCompletionSource? FlushEntered { get; init; }
        public Task? FlushGate { get; init; }
        public Action<int>? OnFlush { get; set; }
        public CancellationToken CommitToken { get; private set; }
        public CancellationToken RollbackToken { get; private set; }
        private int flushCount;

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            Events.Add("begin");
            return BeginFailure is null ? Task.CompletedTask : Task.FromException(BeginFailure);
        }

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            Events.Add("flush");
            this.flushCount++;
            this.OnFlush?.Invoke(this.flushCount);
            if (this.flushCount == FlushFailureAt)
            {
                throw FlushFailure!;
            }

            cancellationToken.ThrowIfCancellationRequested();
            FlushEntered?.TrySetResult();
            if (FlushGate is not null)
            {
                await FlushGate.WaitAsync(cancellationToken);
            }
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            Events.Add("commit");
            CommitToken = cancellationToken;
            CommitEntered?.TrySetResult();
            if (CommitGate is not null)
            {
                if (IgnoreCommitCancellation)
                {
                    await CommitGate;
                }
                else
                {
                    await CommitGate.WaitAsync(cancellationToken);
                }
            }

            AfterCommit?.Invoke();
            if (CommitFailure is not null)
            {
                throw CommitFailure;
            }
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            Events.Add("rollback");
            RollbackToken = cancellationToken;
            return RollbackFailure is null
                ? Task.CompletedTask
                : Task.FromException(RollbackFailure);
        }

        public ValueTask DisposeAsync()
        {
            Events.Add("dispose");
            return DisposeFailure is null
                ? ValueTask.CompletedTask
                : ValueTask.FromException(DisposeFailure);
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            Events.Add("transaction-dispose");
            return TransactionDisposeFailure is null
                ? Task.CompletedTask
                : Task.FromException(TransactionDisposeFailure);
        }
    }

    private sealed class ControllableTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private readonly object gate = new();
        private readonly List<ManualTimer> timers = [];
        private DateTimeOffset currentUtc = startUtc;

        public override DateTimeOffset GetUtcNow()
        {
            lock (this.gate)
            {
                return this.currentUtc;
            }
        }

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            var timer = new ManualTimer(this, callback, state, dueTime);
            lock (this.gate)
            {
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    this.timers.Add(timer);
                }
            }

            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> toFire = [];
            lock (this.gate)
            {
                this.currentUtc += delta;
                foreach (var timer in this.timers)
                {
                    if (!timer.Disposed && timer.DueUtc <= this.currentUtc)
                    {
                        toFire.Add(timer);
                    }
                }

                foreach (var timer in toFire)
                {
                    this.timers.Remove(timer);
                }
            }

            foreach (var timer in toFire)
            {
                timer.Fire();
            }
        }

        private sealed class ManualTimer(
            ControllableTimeProvider owner,
            TimerCallback callback,
            object? state,
            TimeSpan dueTime
        ) : ITimer
        {
            public DateTimeOffset DueUtc { get; private set; } =
                dueTime == Timeout.InfiniteTimeSpan
                    ? DateTimeOffset.MaxValue
                    : owner.GetUtcNow() + dueTime;

            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.gate)
                {
                    if (this.Disposed)
                    {
                        return false;
                    }

                    this.DueUtc =
                        dueTime == Timeout.InfiniteTimeSpan
                            ? DateTimeOffset.MaxValue
                            : owner.GetUtcNow() + dueTime;
                    return true;
                }
            }

            public void Fire() => callback(state);

            public void Dispose() => this.Disposed = true;

            public ValueTask DisposeAsync()
            {
                this.Disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }
}
