using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

[Collection("PersistenceDiagnostics")]
public sealed class CommitCleanupTests
{
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Commit_timeout_defers_transaction_and_session_disposal_until_late_success()
    {
        var session = new ControllableSession { IgnoreCommitCancellation = true };
        var clock = new ControllableTimeProvider(baseUtc);
        var uow = new EfUnitOfWork(session, clock);
        var tx = await uow.BeginTransactionAsync();

        var commitTask = tx.CommitAsync();
        await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(19));
        Assert.False(commitTask.IsCompleted);

        clock.Advance(TimeSpan.FromSeconds(2));
        var ex = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            commitTask.WaitAsync(TimeSpan.FromSeconds(2))
        );
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);

        // Provider COMMIT is still running: no premature tx/session disposal, no compensating rollback, no second commit.
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(0, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);

        // Neither handle nor UoW may be reused.
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CommitAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => tx.RollbackCleanAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());

        // Disposing UoW before provider finishes must return immediately and NOT dispose session prematurely.
        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(0, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);

        // Complete late provider commit -> single owner releases transaction, then session.
        session.CommitGate.TrySetResult();
        await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(1, session.SessionDisposeCount);
        Assert.Equal(
            ["begin", "flush", "commit-start", "commit-end", "tx-dispose", "session-dispose"],
            session.Events.ToArray()
        );
    }

    [Fact]
    public async Task Commit_timeout_runs_transaction_cleanup_even_if_uow_is_never_disposed_and_defers_session_until_later_dispose()
    {
        var session = new ControllableSession { IgnoreCommitCancellation = true };
        var clock = new ControllableTimeProvider(baseUtc);
        var uow = new EfUnitOfWork(session, clock);
        var tx = await uow.BeginTransactionAsync();

        var commitTask = tx.CommitAsync();
        await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(21));
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            commitTask.WaitAsync(TimeSpan.FromSeconds(2))
        );

        Assert.Equal(0, session.TransactionDisposeCount);

        // Complete provider commit WITHOUT calling uow.DisposeAsync(): tx cleanup must still run automatically.
        session.CommitGate.TrySetResult();
        await session.TransactionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);

        // Later explicit UoW disposal releases session exactly once.
        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(1, session.SessionDisposeCount);
        Assert.Equal(0, session.RollbackCount);
    }

    [Theory]
    [InlineData("fault")]
    [InlineData("cancel")]
    public async Task Commit_timeout_observes_late_failure_or_cancellation_via_diagnostics_without_secret_leak_and_cleans_up(
        string lateOutcome
    )
    {
        var (listener, cleanupTrace) = InstallRecordingTraceListener();
        try
        {
            var session = new ControllableSession { IgnoreCommitCancellation = true };
            var clock = new ControllableTimeProvider(baseUtc);
            var uow = new EfUnitOfWork(session, clock);
            var tx = await uow.BeginTransactionAsync();

            var commitTask = tx.CommitAsync();
            await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            clock.Advance(TimeSpan.FromSeconds(21));
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                commitTask.WaitAsync(TimeSpan.FromSeconds(2))
            );
            await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(0, session.TransactionDisposeCount);
            Assert.Equal(0, session.SessionDisposeCount);

            if (lateOutcome == "fault")
            {
                session.CommitGate.TrySetException(
                    new IOException("secret-password=topsecret-db-detail")
                );
            }
            else
            {
                session.CommitGate.TrySetCanceled();
            }

            await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(1, session.TransactionDisposeCount);
            Assert.Equal(1, session.SessionDisposeCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.NotEmpty(listener.Messages);
            Assert.All(
                listener.Messages,
                m => Assert.DoesNotContain("topsecret-db-detail", m, StringComparison.Ordinal)
            );
        }
        finally
        {
            cleanupTrace();
        }
    }

    [Fact]
    public async Task Commit_timeout_with_cleanup_failure_and_throwing_diagnostic_sink_still_releases_session()
    {
        var (listener, cleanupTrace) = InstallThrowingTraceListener();
        try
        {
            var session = new ControllableSession
            {
                IgnoreCommitCancellation = true,
                TransactionDisposeFailure = new InvalidOperationException("tx dispose failed"),
                SessionDisposeFailure = new IOException("session dispose failed"),
            };
            var clock = new ControllableTimeProvider(baseUtc);
            var uow = new EfUnitOfWork(session, clock);
            var tx = await uow.BeginTransactionAsync();

            var commitTask = tx.CommitAsync();
            await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            clock.Advance(TimeSpan.FromSeconds(21));
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                commitTask.WaitAsync(TimeSpan.FromSeconds(2))
            );
            await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

            session.CommitGate.TrySetException(new IOException("late commit failure"));
            await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Equal(1, session.TransactionDisposeCount);
            Assert.Equal(1, session.SessionDisposeCount);
            await WaitUntilAsync(
                () => listener.ThrowCount >= 3,
                TimeSpan.FromSeconds(2),
                "The session disposal failure was not reported."
            );
            Assert.True(listener.ThrowCount >= 3);
        }
        finally
        {
            cleanupTrace();
        }
    }

    [Fact]
    public async Task Deferred_tx_dispose_exceeding_5s_timeout_does_not_allow_concurrent_session_dispose()
    {
        var session = new ControllableSession
        {
            IgnoreCommitCancellation = true,
            TransactionDisposeGate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            ),
            IgnoreTransactionDisposeCancellation = true,
        };
        var clock = new ControllableTimeProvider(baseUtc);
        var uow = new EfUnitOfWork(session, clock);
        var tx = await uow.BeginTransactionAsync();

        var commitTask = tx.CommitAsync();
        await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(21));
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            commitTask.WaitAsync(TimeSpan.FromSeconds(2))
        );
        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

        // Release provider commit -> enters TransactionDisposeAsync which hangs beyond 5s cleanup timeout.
        session.CommitGate.TrySetResult();
        await session.TransactionDisposeEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Advance past 5s cleanup timeout: session MUST NOT be disposed while tx dispose is still in flight.
        clock.Advance(TimeSpan.FromSeconds(6));
        await Task.Yield();
        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);

        // Once tx dispose finally finishes, session dispose runs immediately in order.
        session.TransactionDisposeGate.TrySetResult();
        await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(1, session.SessionDisposeCount);
        Assert.Equal(
            [
                "begin",
                "flush",
                "commit-start",
                "commit-end",
                "tx-dispose-start",
                "tx-dispose-end",
                "session-dispose",
            ],
            session.Events.ToArray()
        );
    }

    [Fact]
    public async Task ExecuteAsync_commit_timeout_defers_session_disposal_and_does_not_rollback()
    {
        var session = new ControllableSession { IgnoreCommitCancellation = true };
        var clock = new ControllableTimeProvider(baseUtc);
        var uow = new EfUnitOfWork(session, clock);

        var executeTask = uow.ExecuteAsync((_, _) => Task.FromResult(42));
        await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(21));
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            executeTask.WaitAsync(TimeSpan.FromSeconds(2))
        );

        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(0, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);

        await uow.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(0, session.SessionDisposeCount);

        session.CommitGate.TrySetResult();
        await session.SessionDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(1, session.SessionDisposeCount);
        Assert.Equal(0, session.RollbackCount);
    }

    [Fact]
    public async Task Real_di_async_scope_and_dbcontext_defer_disposal_until_in_flight_commit_completes()
    {
        var events = new ConcurrentQueue<string>();
        var commitEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var commitGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var txDisposeCompleted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var clock = new ControllableTimeProvider(baseUtc);

        await using var fakeConnection = new ControllableDbConnection(
            events,
            commitEntered,
            commitGate,
            txDisposeCompleted
        );

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_commit_cleanup_di;Username=test;Password=test"
        );
        // Replace DbContextOptions<BrewBotDbContext> to use our in-process fake DbConnection (no live DB).
        var existingOptions = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<BrewBotDbContext>))
            .ToList();
        foreach (var d in existingOptions)
        {
            services.Remove(d);
        }

        services.AddScoped<DbContextOptions<BrewBotDbContext>>(_ =>
            new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(fakeConnection).Options
        );

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        BrewBotDbContext capturedContext;
        IUnitOfWork capturedUow;

        await using (var scope = provider.CreateAsyncScope())
        {
            capturedContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            capturedUow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            fakeConnection.ContextAliveCheck = () => !IsContextDisposed(capturedContext);

            var tx = await capturedUow.BeginTransactionAsync();
            var commitTask = tx.CommitAsync();
            await commitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            clock.Advance(TimeSpan.FromSeconds(21));
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                commitTask.WaitAsync(TimeSpan.FromSeconds(2))
            );

            // Transaction and DbContext must still be alive before scope exits.
            Assert.Equal(0, fakeConnection.LastTransaction!.DisposeCount);
            Assert.False(IsContextDisposed(capturedContext));
        }

        // Scope has exited (DI called DisposeAsync on both EfUnitOfWork and BrewBotDbContext).
        // Neither DbTransaction nor BrewBotDbContext may be disposed while provider COMMIT is still running!
        Assert.Equal(0, fakeConnection.LastTransaction!.DisposeCount);
        Assert.False(IsContextDisposed(capturedContext));

        // Repeated disposal on context is idempotent.
        await capturedContext.DisposeAsync();
        capturedContext.Dispose();
        Assert.False(IsContextDisposed(capturedContext));

        // Complete late provider commit -> tx disposed FIRST (while context is still alive), then context disposed!
        commitGate.TrySetResult();
        await txDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await WaitUntilAsync(
            () => IsContextDisposed(capturedContext),
            TimeSpan.FromSeconds(2),
            "BrewBotDbContext deferred disposal did not complete."
        );

        Assert.Equal(1, fakeConnection.LastTransaction.CommitCount);
        Assert.Equal(0, fakeConnection.LastTransaction.RollbackCount);
        Assert.Equal(1, fakeConnection.LastTransaction.DisposeCount);
        Assert.True(fakeConnection.ContextWasAliveDuringTxDispose);
        Assert.True(IsContextDisposed(capturedContext));
    }

    [Fact]
    public async Task Real_di_async_scope_exiting_after_late_commit_completion_disposes_context_idempotently()
    {
        var events = new ConcurrentQueue<string>();
        var commitEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var commitGate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var txDisposeCompleted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var clock = new ControllableTimeProvider(baseUtc);

        await using var fakeConnection = new ControllableDbConnection(
            events,
            commitEntered,
            commitGate,
            txDisposeCompleted
        );

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_commit_cleanup_di_after;Username=test;Password=test"
        );
        var existingOptions = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<BrewBotDbContext>))
            .ToList();
        foreach (var d in existingOptions)
        {
            services.Remove(d);
        }

        services.AddScoped<DbContextOptions<BrewBotDbContext>>(_ =>
            new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(fakeConnection).Options
        );

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        BrewBotDbContext capturedContext;

        await using (var scope = provider.CreateAsyncScope())
        {
            capturedContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            fakeConnection.ContextAliveCheck = () => !IsContextDisposed(capturedContext);

            var tx = await uow.BeginTransactionAsync();
            var commitTask = tx.CommitAsync();
            await commitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            clock.Advance(TimeSpan.FromSeconds(21));
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                commitTask.WaitAsync(TimeSpan.FromSeconds(2))
            );

            // Late provider commit finishes BEFORE exiting DI scope.
            commitGate.TrySetResult();
            await txDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal(1, fakeConnection.LastTransaction!.DisposeCount);
            Assert.True(fakeConnection.ContextWasAliveDuringTxDispose);
            Assert.False(IsContextDisposed(capturedContext));
        }

        // The provider signal precedes the EF wrapper finishing its own cleanup.
        await WaitUntilAsync(
            () => IsContextDisposed(capturedContext),
            TimeSpan.FromSeconds(2),
            "BrewBotDbContext disposal after late completion did not finish."
        );
        Assert.True(IsContextDisposed(capturedContext));
        Assert.Equal(1, fakeConnection.LastTransaction!.CommitCount);
        Assert.Equal(0, fakeConnection.LastTransaction.RollbackCount);
        Assert.Equal(1, fakeConnection.LastTransaction.DisposeCount);

        // Repeated disposal remains idempotent.
        await capturedContext.DisposeAsync();
        capturedContext.Dispose();
    }

    [Fact]
    public async Task Commit_completing_just_before_deadline_succeeds_without_deferred_cleanup()
    {
        var session = new ControllableSession { IgnoreCommitCancellation = true };
        var clock = new ControllableTimeProvider(baseUtc);
        await using var uow = new EfUnitOfWork(session, clock);
        var tx = await uow.BeginTransactionAsync();

        var commitTask = tx.CommitAsync();
        await session.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromMilliseconds(19_999));
        Assert.False(commitTask.IsCompleted);

        session.CommitGate.TrySetResult();
        await commitTask.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(1, session.TransactionDisposeCount);
        Assert.Equal(0, session.SessionDisposeCount);
    }

    [Fact]
    public async Task Real_di_session_delayed_tx_dispose_past_5s_timeout_does_not_dispose_dbcontext_early()
    {
        var diagCount = 0;
        var timeoutDiagnosticSeen = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var (listener, cleanupTrace) = InstallRecordingTraceListener(message =>
        {
            if (message.Contains("deferred transaction disposal", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref diagCount);
                timeoutDiagnosticSeen.TrySetResult();
            }
        });
        try
        {
            var events = new ConcurrentQueue<string>();
            var commitEntered = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var commitGate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var txDisposeEntered = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var txDisposeGate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var txDisposeCompleted = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var clock = new ControllableTimeProvider(baseUtc);

            await using var fakeConnection = new ControllableDbConnection(
                events,
                commitEntered,
                commitGate,
                txDisposeCompleted,
                txDisposeEntered,
                txDisposeGate
            );

            var services = new ServiceCollection();
            services.AddSingleton<TimeProvider>(clock);
            services.AddBrewBotPersistence(
                "Host=localhost;Database=brewbot_commit_cleanup_c1_di;Username=test;Password=test"
            );
            var existingOptions = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<BrewBotDbContext>))
                .ToList();
            foreach (var d in existingOptions)
            {
                services.Remove(d);
            }

            services.AddScoped<DbContextOptions<BrewBotDbContext>>(_ =>
                new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(fakeConnection).Options
            );

            await using var provider = services.BuildServiceProvider(validateScopes: true);
            BrewBotDbContext capturedContext;

            await using (var scope = provider.CreateAsyncScope())
            {
                capturedContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                fakeConnection.ContextAliveCheck = () => !IsContextDisposed(capturedContext);

                var tx = await uow.BeginTransactionAsync();
                var commitTask = tx.CommitAsync();
                await commitEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

                clock.Advance(TimeSpan.FromSeconds(21));
                await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                    commitTask.WaitAsync(TimeSpan.FromSeconds(2))
                );
            }

            // Scope exited; provider COMMIT is still in flight.
            Assert.False(IsContextDisposed(capturedContext));
            Assert.Equal(0, fakeConnection.LastTransaction!.DisposeCount);

            // Late provider COMMIT completes -> enters real DbTransaction.DisposeAsync which is gated.
            commitGate.TrySetResult();
            await txDisposeEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.False(IsContextDisposed(capturedContext));

            // Advance clock past 5s cleanup timeout and wait for deterministic diagnostic signal.
            clock.Advance(TimeSpan.FromSeconds(6));
            await timeoutDiagnosticSeen.Task.WaitAsync(TimeSpan.FromSeconds(2));
            for (var i = 0; i < 16; i++)
            {
                await Task.Yield();
            }

            // Real DbTransaction.DisposeAsync is STILL running:
            // no subsequent session/context cleanup step may start and BrewBotDbContext MUST NOT be disposed!
            Assert.Equal(1, Volatile.Read(ref diagCount));
            Assert.Equal(2, clock.TimerCount);
            Assert.Equal(0, fakeConnection.CloseCount);
            Assert.False(IsContextDisposed(capturedContext));

            // Release DbTransaction.DisposeAsync -> finishes while context is alive, then context disposes once.
            txDisposeGate.TrySetResult();
            await txDisposeCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await WaitUntilAsync(
                () => IsContextDisposed(capturedContext),
                TimeSpan.FromSeconds(2),
                "BrewBotDbContext deferred disposal did not complete after tx dispose finished."
            );

            Assert.True(fakeConnection.ContextWasAliveDuringTxDispose);
            Assert.Equal(1, fakeConnection.LastTransaction.CommitCount);
            Assert.Equal(0, fakeConnection.LastTransaction.RollbackCount);
            Assert.Equal(1, fakeConnection.LastTransaction.DisposeCount);
            Assert.True(IsContextDisposed(capturedContext));
            Assert.Equal(
                ["dbtx:commit-start", "dbtx:commit-end", "dbtx:dispose-start", "dbtx:dispose-end"],
                events.ToArray()
            );
            Assert.NotEmpty(listener.Messages);
        }
        finally
        {
            cleanupTrace();
        }
    }

    private static bool IsContextDisposed(BrewBotDbContext context)
    {
        try
        {
            _ = context.ChangeTracker;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, string message)
    {
        var sw = Stopwatch.StartNew();
        while (!predicate())
        {
            if (sw.Elapsed > timeout)
            {
                throw new TimeoutException(message);
            }

            await Task.Yield();
        }
    }

    private static (RecordingTraceListener Listener, Action Cleanup) InstallRecordingTraceListener(
        Action<string>? onMessage = null
    )
    {
        var originalListeners = new TraceListener[Trace.Listeners.Count];
        Trace.Listeners.CopyTo(originalListeners, 0);
        var originalAutoFlush = Trace.AutoFlush;
        var listener = new RecordingTraceListener(onMessage);
        Trace.Listeners.Add(listener);
        return (
            listener,
            () =>
            {
                Trace.Listeners.Clear();
                Trace.Listeners.AddRange(originalListeners);
                Trace.AutoFlush = originalAutoFlush;
            }
        );
    }

    private static (ThrowingTraceListener Listener, Action Cleanup) InstallThrowingTraceListener()
    {
        var originalListeners = new TraceListener[Trace.Listeners.Count];
        Trace.Listeners.CopyTo(originalListeners, 0);
        var originalAutoFlush = Trace.AutoFlush;
        var listener = new ThrowingTraceListener();
        Trace.Listeners.Add(listener);
        return (
            listener,
            () =>
            {
                Trace.Listeners.Clear();
                Trace.Listeners.AddRange(originalListeners);
                Trace.AutoFlush = originalAutoFlush;
            }
        );
    }

    private sealed class RecordingTraceListener(Action<string>? onMessage = null) : TraceListener
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public override void Write(string? message)
        {
            if (message is not null)
            {
                Messages.Enqueue(message);
                onMessage?.Invoke(message);
            }
        }

        public override void WriteLine(string? message)
        {
            if (message is not null)
            {
                Messages.Enqueue(message);
                onMessage?.Invoke(message);
            }
        }
    }

    private sealed class ThrowingTraceListener : TraceListener
    {
        private int throwCount;
        public int ThrowCount => Volatile.Read(ref this.throwCount);

        public override void Write(string? message)
        {
            Interlocked.Increment(ref this.throwCount);
            throw new InvalidOperationException("diagnostic sink failure");
        }

        public override void WriteLine(string? message)
        {
            Interlocked.Increment(ref this.throwCount);
            throw new InvalidOperationException("diagnostic sink failure");
        }
    }

    private sealed class ControllableSession : IUnitOfWorkSession
    {
        private int commitCount;
        private int rollbackCount;
        private int txDisposeCount;
        private int sessionDisposeCount;

        public ConcurrentQueue<string> Events { get; } = new();
        public TaskCompletionSource CommitEntered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CommitGate { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource TransactionDisposeEntered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource TransactionDisposeCompleted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SessionDisposeCompleted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IgnoreCommitCancellation { get; init; }
        public TaskCompletionSource? TransactionDisposeGate { get; init; }
        public bool IgnoreTransactionDisposeCancellation { get; init; }
        public Exception? TransactionDisposeFailure { get; init; }
        public Exception? SessionDisposeFailure { get; init; }

        public int CommitCount => Volatile.Read(ref this.commitCount);
        public int RollbackCount => Volatile.Read(ref this.rollbackCount);
        public int TransactionDisposeCount => Volatile.Read(ref this.txDisposeCount);
        public int SessionDisposeCount => Volatile.Read(ref this.sessionDisposeCount);

        public bool HasQueryFault => false;

        public IQueryable<T> GetTable<T>()
            where T : class => Enumerable.Empty<T>().AsQueryable();

        public void Add<T>(T entity)
            where T : class { }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            Events.Enqueue("begin");
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            Events.Enqueue("flush");
            return Task.CompletedTask;
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref this.commitCount);
            Events.Enqueue("commit-start");
            CommitEntered.TrySetResult();
            try
            {
                if (IgnoreCommitCancellation)
                {
                    await CommitGate.Task;
                }
                else
                {
                    await CommitGate.Task.WaitAsync(cancellationToken);
                }
            }
            finally
            {
                Events.Enqueue("commit-end");
            }
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref this.rollbackCount);
            Events.Enqueue("rollback");
            return Task.CompletedTask;
        }

        public async Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref this.txDisposeCount);
            if (TransactionDisposeGate is not null)
            {
                Events.Enqueue("tx-dispose-start");
                TransactionDisposeEntered.TrySetResult();
                try
                {
                    if (IgnoreTransactionDisposeCancellation)
                    {
                        await TransactionDisposeGate.Task;
                    }
                    else
                    {
                        await TransactionDisposeGate.Task.WaitAsync(cancellationToken);
                    }
                }
                finally
                {
                    Events.Enqueue("tx-dispose-end");
                    TransactionDisposeCompleted.TrySetResult();
                }
            }
            else
            {
                Events.Enqueue("tx-dispose");
                TransactionDisposeEntered.TrySetResult();
                TransactionDisposeCompleted.TrySetResult();
            }

            if (TransactionDisposeFailure is not null)
            {
                throw TransactionDisposeFailure;
            }
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref this.sessionDisposeCount);
            Events.Enqueue("session-dispose");
            SessionDisposeCompleted.TrySetResult();
            return SessionDisposeFailure is null
                ? ValueTask.CompletedTask
                : ValueTask.FromException(SessionDisposeFailure);
        }
    }

    private sealed class ControllableDbConnection(
        ConcurrentQueue<string> events,
        TaskCompletionSource commitEntered,
        TaskCompletionSource commitGate,
        TaskCompletionSource txDisposeCompleted,
        TaskCompletionSource? txDisposeEntered = null,
        TaskCompletionSource? txDisposeGate = null
    ) : DbConnection
    {
        private int closeCount;

        public int CloseCount => Volatile.Read(ref this.closeCount);
        public ControllableDbTransaction? LastTransaction { get; private set; }
        public Func<bool>? ContextAliveCheck { get; set; }
        public bool ContextWasAliveDuringTxDispose { get; private set; }

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "fake";
        public override string DataSource => "fake";
        public override string ServerVersion => "18.0";
        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close()
        {
            Interlocked.Increment(ref this.closeCount);
            events.Enqueue("conn:close");
        }

        public override Task CloseAsync()
        {
            Interlocked.Increment(ref this.closeCount);
            events.Enqueue("conn:close-async");
            return Task.CompletedTask;
        }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        {
            var tx = new ControllableDbTransaction(
                this,
                events,
                commitEntered,
                commitGate,
                txDisposeCompleted,
                txDisposeEntered,
                txDisposeGate,
                () =>
                {
                    if (ContextAliveCheck is not null)
                    {
                        ContextWasAliveDuringTxDispose = ContextAliveCheck();
                    }
                }
            );
            LastTransaction = tx;
            return tx;
        }

        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }

    private sealed class ControllableDbTransaction(
        DbConnection connection,
        ConcurrentQueue<string> events,
        TaskCompletionSource commitEntered,
        TaskCompletionSource commitGate,
        TaskCompletionSource txDisposeCompleted,
        TaskCompletionSource? txDisposeEntered,
        TaskCompletionSource? txDisposeGate,
        Action onDispose
    ) : DbTransaction
    {
        private int commitCount;
        private int rollbackCount;
        private int disposeCount;

        public int CommitCount => Volatile.Read(ref this.commitCount);
        public int RollbackCount => Volatile.Read(ref this.rollbackCount);
        public int DisposeCount => Volatile.Read(ref this.disposeCount);

        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => connection;

        public override void Commit() => Interlocked.Increment(ref this.commitCount);

        public override async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref this.commitCount);
            events.Enqueue("dbtx:commit-start");
            commitEntered.TrySetResult();
            try
            {
                await commitGate.Task;
            }
            finally
            {
                events.Enqueue("dbtx:commit-end");
            }
        }

        public override void Rollback() => Interlocked.Increment(ref this.rollbackCount);

        public override Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref this.rollbackCount);
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref this.disposeCount);
                events.Enqueue("dbtx:dispose");
                onDispose();
                txDisposeCompleted.TrySetResult();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref this.disposeCount);
            if (txDisposeGate is not null)
            {
                events.Enqueue("dbtx:dispose-start");
                txDisposeEntered?.TrySetResult();
                try
                {
                    await txDisposeGate.Task;
                }
                finally
                {
                    onDispose();
                    events.Enqueue("dbtx:dispose-end");
                    txDisposeCompleted.TrySetResult();
                }
            }
            else
            {
                events.Enqueue("dbtx:dispose-async");
                txDisposeEntered?.TrySetResult();
                onDispose();
                txDisposeCompleted.TrySetResult();
            }
        }
    }

    private sealed class ControllableTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private readonly object gate = new();
        private readonly List<ManualTimer> timers = [];
        private DateTimeOffset currentUtc = startUtc;

        public int TimerCount
        {
            get
            {
                lock (this.gate)
                {
                    return this.timers.Count;
                }
            }
        }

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
            var timer = new ManualTimer(this, callback, state);
            lock (this.gate)
            {
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    timer.FireAt = this.currentUtc + dueTime;
                }

                this.timers.Add(timer);
            }

            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> due = [];
            lock (this.gate)
            {
                this.currentUtc += delta;
                foreach (var timer in this.timers)
                {
                    if (!timer.Disposed && timer.FireAt is { } at && at <= this.currentUtc)
                    {
                        timer.FireAt = null;
                        due.Add(timer);
                    }
                }
            }

            foreach (var timer in due)
            {
                timer.Invoke();
            }
        }

        private sealed class ManualTimer(
            ControllableTimeProvider owner,
            TimerCallback callback,
            object? state
        ) : ITimer
        {
            public DateTimeOffset? FireAt { get; set; }
            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.gate)
                {
                    if (Disposed)
                    {
                        return false;
                    }

                    FireAt =
                        dueTime == Timeout.InfiniteTimeSpan ? null : owner.currentUtc + dueTime;
                    return true;
                }
            }

            public void Invoke() => callback(state);

            public void Dispose()
            {
                lock (owner.gate)
                {
                    Disposed = true;
                    FireAt = null;
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
