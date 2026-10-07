using System.Diagnostics;
using System.Runtime.ExceptionServices;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly IUnitOfWorkSession _session;
    private readonly TimeProvider _timeProvider;
    private int _executionState;

    public EfUnitOfWork(BrewBotDbContext context, TimeProvider timeProvider)
        : this(new EfUnitOfWorkSession(context), timeProvider)
    {
    }

    internal EfUnitOfWork(IUnitOfWorkSession session, TimeProvider timeProvider)
    {
        _session = session;
        _timeProvider = timeProvider;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Interlocked.CompareExchange(ref _executionState, 1, 0) != 0)
        {
            throw new InvalidOperationException("A Unit of Work instance can execute only one operation.");
        }

        var scope = new UnitOfWorkScope(_session);
        var beginAttempted = false;
        var commitStarted = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            beginAttempted = true;
            await _session.BeginAsync(cancellationToken);
            var result = await action(scope, cancellationToken);
            scope.ThrowIfFaulted();
            scope.Close();
            await _session.FlushAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            using var commitTimeout = new CancellationTokenSource(CommitTimeout, _timeProvider);
            commitStarted = true;
            await _session.CommitAsync(commitTimeout.Token);

            Interlocked.Exchange(ref _executionState, 2);
            await DisposeAfterCommitAsync();
            return result;
        }
        catch (Exception failure)
        {
            scope.Close();
            if (commitStarted)
            {
                var unknownOutcome = new CommitOutcomeUnknownException(failure);
                await DisposePreservingAsync(unknownOutcome);
                Interlocked.Exchange(ref _executionState, 2);
                ExceptionDispatchInfo.Capture(unknownOutcome).Throw();
            }

            var primaryFailure = scope.FirstFailure ?? failure;
            if (beginAttempted)
            {
                await RollbackPreservingAsync(primaryFailure);
            }

            await DisposePreservingAsync(primaryFailure);
            Interlocked.Exchange(ref _executionState, 2);
            ExceptionDispatchInfo.Capture(primaryFailure).Throw();
            throw new InvalidOperationException("Unreachable exception dispatch.");
        }
    }

    private async Task RollbackPreservingAsync(Exception primaryFailure)
    {
        try
        {
            using var rollbackTimeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.RollbackAsync(rollbackTimeout.Token).WaitAsync(rollbackTimeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private async Task DisposePreservingAsync(Exception primaryFailure)
    {
        try
        {
            using var disposalTimeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.DisposeAsync().AsTask().WaitAsync(disposalTimeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private async Task DisposeAfterCommitAsync()
    {
        try
        {
            using var disposalTimeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.DisposeAsync().AsTask().WaitAsync(disposalTimeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            Trace.TraceError("Persistence cleanup failed after a confirmed commit: {0}", cleanupFailure.GetType().Name);
        }
    }

    private static void AttachCleanupFailure(Exception primaryFailure, Exception cleanupFailure)
    {
        if (primaryFailure.Data["PersistenceCleanupFailure"] is List<Exception> failures)
        {
            failures.Add(cleanupFailure);
        }
        else if (primaryFailure.Data["PersistenceCleanupFailure"] is Exception previousFailure)
        {
            primaryFailure.Data["PersistenceCleanupFailure"] = new List<Exception> { previousFailure, cleanupFailure };
        }
        else
        {
            primaryFailure.Data["PersistenceCleanupFailure"] = cleanupFailure;
        }
    }

    private sealed class UnitOfWorkScope(IUnitOfWorkSession session) : IUnitOfWorkScope
    {
        private int _active = 1;
        private Exception? _firstFailure;

        public Exception? FirstFailure => Volatile.Read(ref _firstFailure);

        public async Task FlushAsync(CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref _active) == 0)
            {
                throw new InvalidOperationException("The Unit of Work scope is no longer active.");
            }

            if (FirstFailure is not null)
            {
                throw new InvalidOperationException("The Unit of Work scope has already failed.");
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await session.FlushAsync(cancellationToken);
            }
            catch (Exception failure)
            {
                Interlocked.CompareExchange(ref _firstFailure, failure, null);
                throw;
            }
        }

        public void ThrowIfFaulted()
        {
            if (FirstFailure is { } failure)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        public void Close() => Interlocked.Exchange(ref _active, 0);
    }
}
