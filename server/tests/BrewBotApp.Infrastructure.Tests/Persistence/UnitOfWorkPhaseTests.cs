using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class UnitOfWorkPhaseTests
{
    [Fact]
    public async Task Execute_flushes_callback_work_then_commits()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var result = await unitOfWork.ExecuteAsync(async (scope, cancellationToken) =>
        {
            session.Events.Add("callback-start");
            await scope.FlushAsync(cancellationToken);
            session.Events.Add("callback-end");
            return 42;
        });

        Assert.Equal(42, result);
        Assert.Equal(new[] { "begin", "callback-start", "flush", "callback-end", "flush", "commit", "dispose" }, session.Events);
    }

    [Fact]
    public async Task Nested_execution_is_rejected_and_scope_expires_after_callback()
    {
        var session = new RecordingSession();
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        IUnitOfWorkScope? savedScope = null;

        await unitOfWork.ExecuteAsync(async (scope, cancellationToken) =>
        {
            savedScope = scope;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteAsync((_, _) => Task.FromResult(0), cancellationToken));
            return 0;
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => savedScope!.FlushAsync());
        Assert.Equal(1, session.Events.Count(value => value == "begin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1)));
    }

    [Fact]
    public async Task Cancellation_after_commit_begins_does_not_change_confirmed_success()
    {
        using var cancellation = new CancellationTokenSource();
        var session = new RecordingSession { AfterCommit = cancellation.Cancel };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var result = await unitOfWork.ExecuteAsync((_, _) => Task.FromResult(73), cancellation.Token);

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

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => unitOfWork.ExecuteAsync(async (scope, token) =>
        {
            await scope.FlushAsync(token);
            cancellation.Cancel();
            return 1;
        }, cancellation.Token));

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

        var actual = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() => unitOfWork.ExecuteAsync<int>((scope, _) =>
        {
            saved = scope;
            throw original;
        }));

        Assert.Same(original, actual);
        Assert.Equal(new[] { "begin", "rollback", "dispose" }, session.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(() => saved!.FlushAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1)));
    }

    [Fact]
    public async Task Caught_flush_failure_poisons_scope_and_rolls_back_first_flush()
    {
        var original = new IOException("second flush failed");
        var session = new RecordingSession { FlushFailureAt = 2, FlushFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        IUnitOfWorkScope? saved = null;

        var actual = await Assert.ThrowsAsync<IOException>(() => unitOfWork.ExecuteAsync(async (scope, token) =>
        {
            saved = scope;
            await scope.FlushAsync(token);
            await Assert.ThrowsAsync<IOException>(() => scope.FlushAsync(token));
            return 17;
        }));

        Assert.Same(original, actual);
        Assert.Equal(new[] { "begin", "flush", "flush", "rollback", "dispose" }, session.Events);
        await Assert.ThrowsAsync<InvalidOperationException>(() => saved!.FlushAsync());
    }

    [Fact]
    public async Task Callback_unknown_outcome_from_final_flush_is_precommit_and_cleaned_up()
    {
        var original = new CommitOutcomeUnknownException(new IOException("flush source"));
        var session = new RecordingSession { FlushFailureAt = 1, FlushFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1)));

        Assert.Same(original, actual);
        Assert.Equal(new[] { "begin", "flush", "rollback", "dispose" }, session.Events);
    }

    [Fact]
    public async Task Begin_failure_is_rolled_back_and_disposed_without_losing_failure()
    {
        var original = new IOException("begin failed");
        var session = new RecordingSession { BeginFailure = original };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<IOException>(() => unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1)));

        Assert.Same(original, actual);
        Assert.Equal(new[] { "begin", "rollback", "dispose" }, session.Events);
    }

    [Fact]
    public async Task Execute_waits_for_async_commit_and_caller_cancellation_does_not_cancel_commit()
    {
        using var callerCancellation = new CancellationTokenSource();
        var commitEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCommit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new RecordingSession { CommitEntered = commitEntered, CommitGate = releaseCommit.Task };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);
        var operation = unitOfWork.ExecuteAsync((_, _) => Task.FromResult(29), callerCancellation.Token);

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
            unitOfWork.ExecuteAsync((_, _) => Task.FromResult(1)));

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
            DisposeFailure = new IOException("dispose failed")
        };
        var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync<int>((_, _) => throw original));

        Assert.Same(original, actual);
        var cleanupFailures = Assert.IsType<List<Exception>>(actual.Data["PersistenceCleanupFailure"]);
        Assert.Equal(2, cleanupFailures.Count);
        Assert.All(cleanupFailures, exception => Assert.IsType<IOException>(exception));
        Assert.Contains("rollback", session.Events);
        Assert.Equal("dispose", session.Events[^1]);
    }

    private sealed class RecordingSession : IUnitOfWorkSession
    {
        public List<string> Events { get; } = [];
        public Exception? CommitFailure { get; init; }
        public Exception? RollbackFailure { get; init; }
        public Exception? DisposeFailure { get; init; }
        public Exception? BeginFailure { get; init; }
        public Exception? FlushFailure { get; init; }
        public int? FlushFailureAt { get; init; }
        public Action? AfterCommit { get; init; }
        public TaskCompletionSource? CommitEntered { get; init; }
        public Task? CommitGate { get; init; }
        public CancellationToken CommitToken { get; private set; }
        public CancellationToken RollbackToken { get; private set; }
        private int _flushCount;

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            Events.Add("begin");
            return BeginFailure is null ? Task.CompletedTask : Task.FromException(BeginFailure);
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            Events.Add("flush");
            _flushCount++;
            if (_flushCount == FlushFailureAt)
            {
                return Task.FromException(FlushFailure!);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            Events.Add("commit");
            CommitToken = cancellationToken;
            CommitEntered?.TrySetResult();
            if (CommitGate is not null)
            {
                await CommitGate.WaitAsync(cancellationToken);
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
            return RollbackFailure is null ? Task.CompletedTask : Task.FromException(RollbackFailure);
        }

        public ValueTask DisposeAsync()
        {
            Events.Add("dispose");
            return DisposeFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeFailure);
        }
    }
}
