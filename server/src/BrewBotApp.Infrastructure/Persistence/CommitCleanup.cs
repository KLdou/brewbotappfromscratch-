namespace BrewBotApp.Infrastructure.Persistence;

/// <summary>
/// Owns deferred cleanup for a database COMMIT task that remained in flight past the
/// Unit of Work commit deadline. Ensures transaction, session, and DbContext disposal
/// never race with the still-running provider operation or with each other.
/// If a provider operation hangs forever and never completes, the associated resources
/// cannot be safely disposed until the provider operation stops.
/// </summary>
internal sealed class CommitCleanup
{
    private readonly IUnitOfWorkSession session;
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan cleanupTimeout;
    private readonly object gate = new();
    private bool drainLoopRunning = true;
    private bool isReleased;
    private bool sessionDisposeRequested;
    private bool sessionDisposed;
    private Func<ValueTask>? contextDisposeCallback;
    private bool contextDisposed;

    private CommitCleanup(
        IUnitOfWorkSession session,
        TimeProvider timeProvider,
        TimeSpan cleanupTimeout
    )
    {
        this.session = session;
        this.timeProvider = timeProvider;
        this.cleanupTimeout = cleanupTimeout;
    }

    internal static CommitCleanup Start(
        Task providerCommitTask,
        IUnitOfWorkSession session,
        TimeProvider timeProvider,
        TimeSpan cleanupTimeout
    )
    {
        ArgumentNullException.ThrowIfNull(providerCommitTask);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var cleanup = new CommitCleanup(session, timeProvider, cleanupTimeout);
        session.AttachDeferredCommitCleanup(cleanup);
        _ = cleanup.RunInitialCleanupAsync(providerCommitTask);
        return cleanup;
    }

    internal Task DisposeSessionOrDeferAsync()
    {
        lock (this.gate)
        {
            if (this.sessionDisposed || this.sessionDisposeRequested)
            {
                return Task.CompletedTask;
            }

            this.sessionDisposeRequested = true;
            if (!this.isReleased || this.drainLoopRunning)
            {
                return Task.CompletedTask;
            }

            this.drainLoopRunning = true;
        }

        return DrainPendingDisposalsAsync();
    }

    internal bool TryDeferContextDisposal(Func<ValueTask> disposeBaseAsync)
    {
        ArgumentNullException.ThrowIfNull(disposeBaseAsync);

        lock (this.gate)
        {
            if (this.contextDisposed || this.contextDisposeCallback is not null)
            {
                return true;
            }

            // By drain-loop invariant, isReleased && !drainLoopRunning guarantees no pending
            // transaction or session disposal remains, so the caller can dispose immediately.
            if (this.isReleased && !this.drainLoopRunning)
            {
                this.contextDisposed = true;
                return false;
            }

            this.contextDisposeCallback = disposeBaseAsync;
            return true;
        }
    }

    private async Task RunInitialCleanupAsync(Task providerCommitTask)
    {
        try
        {
            await ObserveProviderCommitAsync(providerCommitTask).ConfigureAwait(false);
            // Pass CancellationToken.None so EfUnitOfWorkSession.DisposeTransactionAsync tracks
            // the actual provider transaction disposal rather than cancelling its own WaitAsync
            // wrapper early at 5 s; RunBoundedStepAsync enforces the 5 s diagnostic boundary
            // externally while still awaiting real completion before releasing session/context.
            await RunBoundedStepAsync(
                    "deferred transaction disposal",
                    () => this.session.DisposeTransactionAsync(CancellationToken.None)
                )
                .ConfigureAwait(false);
            await DrainPendingDisposalsAsync().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            PersistenceDiagnostics.ReportCleanupFailure("deferred commit cleanup", failure);
            lock (this.gate)
            {
                this.drainLoopRunning = false;
                this.isReleased = true;
            }
        }
    }

    private async Task DrainPendingDisposalsAsync()
    {
        while (true)
        {
            bool shouldDisposeSession = false;
            Func<ValueTask>? contextDispose = null;

            lock (this.gate)
            {
                if (this.sessionDisposeRequested && !this.sessionDisposed)
                {
                    this.sessionDisposed = true;
                    shouldDisposeSession = true;
                }
                else if (this.contextDisposeCallback is not null && !this.contextDisposed)
                {
                    this.contextDisposed = true;
                    contextDispose = this.contextDisposeCallback;
                    this.contextDisposeCallback = null;
                }
                else
                {
                    this.drainLoopRunning = false;
                    this.isReleased = true;
                    return;
                }
            }

            if (shouldDisposeSession)
            {
                await RunBoundedStepAsync(
                        "deferred session disposal",
                        () => this.session.DisposeAsync().AsTask()
                    )
                    .ConfigureAwait(false);
            }
            else if (contextDispose is not null)
            {
                await RunBoundedStepAsync(
                        "deferred context disposal",
                        () => contextDispose().AsTask()
                    )
                    .ConfigureAwait(false);
            }
        }
    }

    private static async Task ObserveProviderCommitAsync(Task providerCommitTask)
    {
        try
        {
            await providerCommitTask.ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            PersistenceDiagnostics.ReportCleanupFailure("deferred commit completion", failure);
        }
    }

    private async Task RunBoundedStepAsync(string operation, Func<Task> action)
    {
        using var timeout = new CancellationTokenSource(this.cleanupTimeout, this.timeProvider);
        Task? stepTask = null;
        try
        {
            stepTask = action();
            await stepTask.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            PersistenceDiagnostics.ReportCleanupFailure(operation, failure);
            if (stepTask is not null && !stepTask.IsCompleted)
            {
                // Do not release subsequent resources concurrently while this cleanup step is still in flight.
                try
                {
                    await stepTask.ConfigureAwait(false);
                }
                catch (Exception lateFailure)
                {
                    PersistenceDiagnostics.ReportCleanupFailure(operation, lateFailure);
                }
            }
            else if (
                stepTask is not null
                && stepTask.IsFaulted
                && stepTask.Exception is { } aggregate
                && !aggregate.InnerExceptions.Contains(failure)
            )
            {
                PersistenceDiagnostics.ReportCleanupFailure(
                    operation,
                    aggregate.GetBaseException()
                );
            }
        }
    }
}
