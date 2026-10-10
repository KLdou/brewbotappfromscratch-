using System.Runtime.ExceptionServices;
using BrewBotApp.Application.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly IUnitOfWorkSession _session;
    private readonly TimeProvider _timeProvider;
    private readonly IServiceProvider? _serviceProvider;
    private readonly object _gate = new();
    private TransactionHandle? _activeTransaction;
    private bool _busy;
    private bool _poisoned;
    private bool _disposed;
    private bool _callbackActive;
    private bool _callbackUsed;

    public EfUnitOfWork(BrewBotDbContext context, TimeProvider timeProvider, IServiceProvider serviceProvider)
        : this(new EfUnitOfWorkSession(context ?? throw new ArgumentNullException(nameof(context))), timeProvider, serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
    }

    internal EfUnitOfWork(BrewBotDbContext context, TimeProvider timeProvider)
        : this(new EfUnitOfWorkSession(context ?? throw new ArgumentNullException(nameof(context))), timeProvider, serviceProvider: null)
    {
    }

    internal EfUnitOfWork(IUnitOfWorkSession session, TimeProvider timeProvider)
        : this(session, timeProvider, serviceProvider: null)
    {
    }

    internal EfUnitOfWork(IUnitOfWorkSession session, TimeProvider timeProvider, IServiceProvider? serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _session = session;
        _timeProvider = timeProvider;
        _serviceProvider = serviceProvider;
    }

    public IRepository<T> GetRepository<T>() where T : class
    {
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_busy || _callbackActive)
                throw new InvalidOperationException("The Unit of Work cannot provide a repository while an operation is active.");
            if (_serviceProvider is null)
                throw new InvalidOperationException("GetRepository requires an injected IServiceProvider (not available in legacy constructor).");

            return _serviceProvider.GetRequiredService<IRepository<T>>();
        }
    }

    public IQueryable<T> GetTable<T>() where T : class
    {
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_busy || _callbackActive)
                throw new InvalidOperationException("The Unit of Work cannot provide a query while an operation is active.");
            return _session.GetTable<T>();
        }
    }

    public void Add<T>(T entity) where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            _session.Add(entity);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void AddRange<T>(IEnumerable<T> entities) where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entities);
            var materialized = MaterializeAndValidateRange(entities);
            _session.AddRange(materialized);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Remove<T>(T entity) where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            _session.Remove(entity);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void RemoveRange<T>(IEnumerable<T> entities) where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entities);
            var materialized = MaterializeAndValidateRange(entities);
            _session.RemoveRange(materialized);
        }
        finally
        {
            ExitOperation();
        }
    }

    private static List<T> MaterializeAndValidateRange<T>(IEnumerable<T> entities) where T : class
    {
        var list = new List<T>();
        foreach (var item in entities)
        {
            ArgumentNullException.ThrowIfNull(item);
            list.Add(item);
        }

        return list;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        EnterOperation();
        try
        {
            await SaveCoreAsync(cancellationToken, callbackInternal: false);
        }
        finally
        {
            ExitOperation();
        }
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        EnterOperation();
        try
        {
            return await BeginCoreAsync(cancellationToken, callbackInternal: false);
        }
        finally
        {
            ExitOperation();
        }
    }

    public async Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_busy || _callbackUsed || _activeTransaction is not null)
                throw new InvalidOperationException("The callback Unit of Work adapter is one-shot and cannot overlap another operation.");
            _busy = true;
            _callbackActive = true;
            _callbackUsed = true;
        }

        var scope = new UnitOfWorkScope(this);
        TransactionHandle? transaction = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            transaction = (TransactionHandle)await BeginCoreAsync(cancellationToken, callbackInternal: true);
            var result = await action(scope, cancellationToken);
            scope.ThrowIfFaulted();
            scope.Close();
            cancellationToken.ThrowIfCancellationRequested();
            await CommitCoreAsync(transaction, cancellationToken, callbackInternal: true);
            await DisposeSessionBestEffortAsync();
            return result;
        }
        catch (Exception failure)
        {
            scope.Close();
            var primaryFailure = scope.FirstFailure ?? failure;
            if (transaction is not null && !transaction.IsCompleted)
                await RollbackTransactionPreservingAsync(transaction, primaryFailure, poison: true);
            await DisposeSessionPreservingAsync(primaryFailure);
            ExceptionDispatchInfo.Capture(primaryFailure).Throw();
            throw new InvalidOperationException("Unreachable exception dispatch.");
        }
        finally
        {
            lock (_gate)
            {
                _callbackActive = false;
                _busy = false;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        TransactionHandle? transaction;
        lock (_gate)
        {
            if (_disposed)
                return;
            if (_busy)
                throw new InvalidOperationException("The Unit of Work cannot be disposed while an operation is active.");
            _busy = true;
            transaction = _activeTransaction;
        }

        try
        {
            if (transaction is not null && !transaction.IsCompleted)
                await RollbackTransactionBestEffortAsync(transaction, "implicit Unit of Work disposal");
            await DisposeSessionBestEffortAsync();
        }
        finally
        {
            lock (_gate)
            {
                _disposed = true;
                _poisoned = true;
                _busy = false;
                _activeTransaction = null;
            }
        }
    }

    private async Task SaveCoreAsync(CancellationToken cancellationToken, bool callbackInternal)
    {
        CheckAccess(callbackInternal);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _session.FlushAsync(cancellationToken);
        }
        catch (Exception failure)
        {
            lock (_gate) _poisoned = true;
            if (!callbackInternal && _activeTransaction is { } transaction)
                await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            throw;
        }
    }

    private async Task<IUnitOfWorkTransaction> BeginCoreAsync(CancellationToken cancellationToken, bool callbackInternal)
    {
        CheckAccess(callbackInternal);
        if (_activeTransaction is not null)
            throw new InvalidOperationException("A transaction is already active for this Unit of Work.");

        var attempted = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempted = true;
            await _session.BeginAsync(cancellationToken);
            var transaction = new TransactionHandle(this);
            lock (_gate) _activeTransaction = transaction;
            return transaction;
        }
        catch (Exception failure)
        {
            lock (_gate) _poisoned = true;
            if (attempted)
            {
                await RunCleanupPreservingAsync(failure, token => _session.RollbackAsync(token));
                await RunCleanupPreservingAsync(failure, token => _session.DisposeTransactionAsync(token));
            }
            throw;
        }
    }

    private async Task CommitCoreAsync(TransactionHandle transaction, CancellationToken cancellationToken, bool callbackInternal)
    {
        CheckAccess(callbackInternal);
        EnsureActive(transaction);
        if (_poisoned || _session.HasQueryFault)
            throw new InvalidOperationException("The Unit of Work has failed and cannot commit.");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SaveCoreAsync(cancellationToken, callbackInternal);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception failure)
        {
            if (!transaction.IsCompleted)
                await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            throw;
        }

        if (_poisoned || _session.HasQueryFault)
            throw new InvalidOperationException("The Unit of Work has failed and cannot commit.");

        using var commitTimeout = new CancellationTokenSource(CommitTimeout, _timeProvider);
        try
        {
            await _session.CommitAsync(commitTimeout.Token);
        }
        catch (Exception failure)
        {
            var unknownOutcome = new CommitOutcomeUnknownException(failure);
            lock (_gate)
            {
                _poisoned = true;
                _activeTransaction = null;
                transaction.MarkCompleted();
            }
            await RunCleanupPreservingAsync(unknownOutcome, token => _session.DisposeTransactionAsync(token));
            ExceptionDispatchInfo.Capture(unknownOutcome).Throw();
        }

        lock (_gate)
        {
            _activeTransaction = null;
            transaction.MarkCompleted();
        }
        try
        {
            using var disposalTimeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.DisposeTransactionAsync(disposalTimeout.Token).WaitAsync(disposalTimeout.Token);
        }
        catch (Exception failure)
        {
            lock (_gate) _poisoned = true;
            PersistenceDiagnostics.ReportCleanupFailure("post-commit session cleanup", failure);
        }
    }

    private async Task DisposeTransactionAsync(TransactionHandle transaction)
    {
        EnterCleanupOperation();
        try
        {
            EnsureActive(transaction);
            await RollbackTransactionBestEffortAsync(transaction, "uncommitted transaction disposal");
        }
        finally
        {
            ExitOperation();
        }
    }

    private void EnterCleanupOperation()
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EfUnitOfWork));
            if (_busy || _callbackActive)
                throw new InvalidOperationException("The Unit of Work is already in use.");
            _busy = true;
        }
    }

    private async Task RollbackTransactionPreservingAsync(TransactionHandle transaction, Exception primaryFailure, bool poison)
    {
        lock (_gate)
        {
            if (poison) _poisoned = true;
            if (ReferenceEquals(_activeTransaction, transaction)) _activeTransaction = null;
            transaction.MarkCompleted();
        }
        await RunCleanupPreservingAsync(primaryFailure, token => _session.RollbackAsync(token));
        await RunCleanupPreservingAsync(primaryFailure, token => _session.DisposeTransactionAsync(token));
    }

    private async Task RollbackTransactionBestEffortAsync(TransactionHandle transaction, string operation)
    {
        lock (_gate)
        {
            _poisoned = true;
            if (ReferenceEquals(_activeTransaction, transaction)) _activeTransaction = null;
            transaction.MarkCompleted();
        }
        var failures = new List<Exception>();
        await RunCleanupCollectingAsync(failures, token => _session.RollbackAsync(token));
        await RunCleanupCollectingAsync(failures, token => _session.DisposeTransactionAsync(token));
        foreach (var failure in failures)
            PersistenceDiagnostics.ReportCleanupFailure(operation, failure);
    }

    private async Task RunCleanupPreservingAsync(Exception primaryFailure, Func<CancellationToken, Task> action)
    {
        try
        {
            using var timeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await action(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            lock (_gate) _poisoned = true;
            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private async Task RunCleanupCollectingAsync(List<Exception> failures, Func<CancellationToken, Task> action)
    {
        try
        {
            using var timeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await action(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception failure)
        {
            lock (_gate) _poisoned = true;
            failures.Add(failure);
        }
    }

    private async Task DisposeSessionBestEffortAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.DisposeAsync().AsTask().WaitAsync(timeout.Token);
        }
        catch (Exception failure)
        {
            lock (_gate) _poisoned = true;
            PersistenceDiagnostics.ReportCleanupFailure("Unit of Work session disposal", failure);
        }
    }

    private async Task DisposeSessionPreservingAsync(Exception primaryFailure)
    {
        try
        {
            using var timeout = new CancellationTokenSource(CleanupTimeout, _timeProvider);
            await _session.DisposeAsync().AsTask().WaitAsync(timeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            lock (_gate) _poisoned = true;
            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private void EnterOperation()
    {
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_busy || _callbackActive || _callbackUsed)
                throw new InvalidOperationException("The Unit of Work is already in use or its callback adapter has completed.");
            _busy = true;
        }
    }

    private void ExitOperation()
    {
        lock (_gate) _busy = false;
    }

    private void CheckAccess(bool callbackInternal)
    {
        lock (_gate)
        {
            ThrowIfUnavailable();
            if (_callbackActive && !callbackInternal)
                throw new InvalidOperationException("The callback Unit of Work operation is active.");
        }
    }

    private void EnsureActive(TransactionHandle transaction)
    {
        if (!ReferenceEquals(_activeTransaction, transaction) || transaction.IsCompleted)
            throw new InvalidOperationException("The transaction is no longer active.");
    }

    private void ThrowIfUnavailable()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(EfUnitOfWork));
        if (_poisoned || _session.HasQueryFault) throw new InvalidOperationException("The Unit of Work has failed and cannot be reused.");
    }

    private static void AttachCleanupFailure(Exception primaryFailure, Exception cleanupFailure)
    {
        if (primaryFailure.Data["PersistenceCleanupFailure"] is List<Exception> failures)
            failures.Add(cleanupFailure);
        else if (primaryFailure.Data["PersistenceCleanupFailure"] is Exception previousFailure)
            primaryFailure.Data["PersistenceCleanupFailure"] = new List<Exception> { previousFailure, cleanupFailure };
        else
            primaryFailure.Data["PersistenceCleanupFailure"] = cleanupFailure;
    }

    private sealed class TransactionHandle(EfUnitOfWork owner) : IUnitOfWorkTransaction
    {
        private int _completed;
        public bool IsCompleted => Volatile.Read(ref _completed) != 0;
        public void MarkCompleted() => Interlocked.Exchange(ref _completed, 1);

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            owner.EnterOperation();
            return CommitAsyncCore(cancellationToken);
        }

        private async Task CommitAsyncCore(CancellationToken cancellationToken)
        {
            try { await owner.CommitCoreAsync(this, cancellationToken, callbackInternal: false); }
            finally { owner.ExitOperation(); }
        }

        public async ValueTask DisposeAsync()
        {
            if (IsCompleted) return;
            await owner.DisposeTransactionAsync(this);
        }
    }

    private sealed class UnitOfWorkScope(EfUnitOfWork owner) : IUnitOfWorkScope
    {
        private int _active = 1;
        private int _flushing;
        private Exception? _firstFailure;
        public Exception? FirstFailure => Volatile.Read(ref _firstFailure);

        public async Task FlushAsync(CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref _active) == 0)
                throw new InvalidOperationException("The Unit of Work scope is no longer active.");
            if (Interlocked.CompareExchange(ref _flushing, 1, 0) != 0)
                throw new InvalidOperationException("Overlapping Unit of Work flushes are not supported.");
            if (FirstFailure is not null)
            {
                Interlocked.Exchange(ref _flushing, 0);
                throw new InvalidOperationException("The Unit of Work scope has already failed.");
            }
            try { await owner.SaveCoreAsync(cancellationToken, callbackInternal: true); }
            catch (Exception failure)
            {
                Interlocked.CompareExchange(ref _firstFailure, failure, null);
                throw;
            }
            finally
            {
                Interlocked.Exchange(ref _flushing, 0);
            }
        }

        public void ThrowIfFaulted()
        {
            if (FirstFailure is { } failure) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        public void Close() => Interlocked.Exchange(ref _active, 0);
    }
}
