using System.Runtime.ExceptionServices;
using BrewBotApp.Application.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private static readonly TimeSpan commitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan cleanupTimeout = TimeSpan.FromSeconds(5);
    private readonly IUnitOfWorkSession session;
    private readonly TimeProvider timeProvider;
    private readonly IServiceProvider? serviceProvider;
    private readonly object gate = new();
    private TransactionHandle? activeTransaction;
    private bool busy;
    private bool poisoned;
    private bool disposed;
    private bool callbackActive;
    private bool callbackUsed;
    private bool activeTransactionFlushed;
    private CommitCleanup? pendingCommitCleanup;

    public EfUnitOfWork(
        BrewBotDbContext context,
        TimeProvider timeProvider,
        IServiceProvider serviceProvider
    )
        : this(
            new EfUnitOfWorkSession(context ?? throw new ArgumentNullException(nameof(context))),
            timeProvider,
            serviceProvider
        )
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
    }

    internal EfUnitOfWork(BrewBotDbContext context, TimeProvider timeProvider)
        : this(
            new EfUnitOfWorkSession(context ?? throw new ArgumentNullException(nameof(context))),
            timeProvider,
            serviceProvider: null
        ) { }

    internal EfUnitOfWork(IUnitOfWorkSession session, TimeProvider timeProvider)
        : this(session, timeProvider, serviceProvider: null) { }

    internal EfUnitOfWork(
        IUnitOfWorkSession session,
        TimeProvider timeProvider,
        IServiceProvider? serviceProvider
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.session = session;
        this.timeProvider = timeProvider;
        this.serviceProvider = serviceProvider;
    }

    public IRepository<T> GetRepository<T>()
        where T : class
    {
        lock (this.gate)
        {
            ThrowIfUnavailable();
            if (this.busy || this.callbackActive)
            {
                throw new InvalidOperationException(
                    "The Unit of Work cannot provide a repository while an operation is active."
                );
            }

            if (this.serviceProvider is null)
            {
                throw new InvalidOperationException(
                    "GetRepository requires an injected IServiceProvider (not available in legacy constructor)."
                );
            }

            return this.serviceProvider.GetRequiredService<IRepository<T>>();
        }
    }

    public IQueryable<T> GetTable<T>()
        where T : class
    {
        lock (this.gate)
        {
            ThrowIfUnavailable();
            if (this.busy || this.callbackActive)
            {
                throw new InvalidOperationException(
                    "The Unit of Work cannot provide a query while an operation is active."
                );
            }

            return this.session.GetTable<T>();
        }
    }

    public void Add<T>(T entity)
        where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            this.session.Add(entity);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void AddRange<T>(IEnumerable<T> entities)
        where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entities);
            var materialized = MaterializeAndValidateRange(entities);
            this.session.AddRange(materialized);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Remove<T>(T entity)
        where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            this.session.Remove(entity);
        }
        finally
        {
            ExitOperation();
        }
    }

    public void RemoveRange<T>(IEnumerable<T> entities)
        where T : class
    {
        EnterOperation();
        try
        {
            ArgumentNullException.ThrowIfNull(entities);
            var materialized = MaterializeAndValidateRange(entities);
            this.session.RemoveRange(materialized);
        }
        finally
        {
            ExitOperation();
        }
    }

    private static List<T> MaterializeAndValidateRange<T>(IEnumerable<T> entities)
        where T : class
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

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default
    )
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
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (this.gate)
        {
            ThrowIfUnavailable();
            if (this.busy || this.callbackUsed || this.activeTransaction is not null)
            {
                throw new InvalidOperationException(
                    "The callback Unit of Work adapter is one-shot and cannot overlap another operation."
                );
            }

            this.busy = true;
            this.callbackActive = true;
            this.callbackUsed = true;
        }

        var scope = new UnitOfWorkScope(this);
        TransactionHandle? transaction = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            transaction = (TransactionHandle)
                await BeginCoreAsync(cancellationToken, callbackInternal: true);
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
            {
                await RollbackTransactionPreservingAsync(transaction, primaryFailure, poison: true);
            }

            await DisposeSessionPreservingAsync(primaryFailure);
            ExceptionDispatchInfo.Capture(primaryFailure).Throw();
            throw new InvalidOperationException("Unreachable exception dispatch.");
        }
        finally
        {
            lock (this.gate)
            {
                this.callbackActive = false;
                this.busy = false;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        TransactionHandle? transaction;
        lock (this.gate)
        {
            if (this.disposed)
            {
                return;
            }

            if (this.busy)
            {
                throw new InvalidOperationException(
                    "The Unit of Work cannot be disposed while an operation is active."
                );
            }

            this.busy = true;
            transaction = this.activeTransaction;
        }

        try
        {
            if (transaction is not null && !transaction.IsCompleted)
            {
                await RollbackTransactionBestEffortAsync(
                    transaction,
                    "implicit Unit of Work disposal"
                );
            }

            await DisposeSessionBestEffortAsync();
        }
        finally
        {
            lock (this.gate)
            {
                this.disposed = true;
                this.poisoned = true;
                this.busy = false;
                this.activeTransaction = null;
            }
        }
    }

    private async Task SaveCoreAsync(CancellationToken cancellationToken, bool callbackInternal)
    {
        CheckAccess(callbackInternal);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (this.gate)
            {
                this.activeTransactionFlushed = true;
            }

            await this.session.FlushAsync(cancellationToken);
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            if (!callbackInternal && this.activeTransaction is { } transaction)
            {
                await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            }

            throw;
        }
    }

    private async Task<IUnitOfWorkTransaction> BeginCoreAsync(
        CancellationToken cancellationToken,
        bool callbackInternal
    )
    {
        CheckAccess(callbackInternal);
        if (this.activeTransaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already active for this Unit of Work."
            );
        }

        var attempted = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempted = true;
            await this.session.BeginAsync(cancellationToken);
            var transaction = new TransactionHandle(this);
            lock (this.gate)
            {
                this.activeTransaction = transaction;
                this.activeTransactionFlushed = false;
            }

            return transaction;
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            if (attempted)
            {
                await RunCleanupPreservingAsync(
                    failure,
                    token => this.session.RollbackAsync(token)
                );
                await RunCleanupPreservingAsync(
                    failure,
                    token => this.session.DisposeTransactionAsync(token)
                );
            }
            throw;
        }
    }

    private async Task<bool> CommitCoreAsync(
        TransactionHandle transaction,
        CancellationToken cancellationToken,
        bool callbackInternal,
        DateTimeOffset? expiresAtUtc = null,
        TimeProvider? expiryClock = null
    )
    {
        CheckAccess(callbackInternal);
        EnsureActive(transaction);
        if (this.poisoned || this.session.HasQueryFault)
        {
            throw new InvalidOperationException("The Unit of Work has failed and cannot commit.");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SaveCoreAsync(cancellationToken, callbackInternal);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception failure)
        {
            if (!transaction.IsCompleted)
            {
                await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            }

            throw;
        }

        if (this.poisoned || this.session.HasQueryFault)
        {
            throw new InvalidOperationException("The Unit of Work has failed and cannot commit.");
        }

        if (expiresAtUtc is DateTimeOffset deadline)
        {
            var clock = expiryClock ?? this.timeProvider;
            var utc = clock.GetUtcNow().ToUniversalTime();
            var nowMicros = new DateTimeOffset(utc.UtcTicks - (utc.UtcTicks % 10L), TimeSpan.Zero);
            if (nowMicros >= deadline.ToUniversalTime())
            {
                await RollbackTransactionBestEffortAsync(
                    transaction,
                    "guarded commit confirmation expiry"
                );
                return false;
            }
        }

        using var commitTimeout = new CancellationTokenSource(
            EfUnitOfWork.commitTimeout,
            this.timeProvider
        );
        Task? commitTask = null;
        Task? commitWaitTask = null;
        try
        {
            commitTask = this.session.CommitAsync(commitTimeout.Token);
            commitWaitTask = commitTask.WaitAsync(commitTimeout.Token);
            await commitWaitTask;
        }
        catch (Exception failure)
        {
            var unknownOutcome = new CommitOutcomeUnknownException(failure);
            lock (this.gate)
            {
                this.poisoned = true;
                this.activeTransaction = null;
                transaction.MarkCompleted();
            }

            var deadlineWon =
                commitTask is not null
                && (
                    !commitTask.IsCompleted
                    || (
                        commitWaitTask is { IsCanceled: true }
                        && commitTimeout.IsCancellationRequested
                        && failure is OperationCanceledException canceled
                        && canceled.CancellationToken == commitTimeout.Token
                    )
                );

            if (deadlineWon)
            {
                var deferredCleanup = CommitCleanup.Start(
                    commitTask!,
                    this.session,
                    this.timeProvider,
                    cleanupTimeout
                );
                lock (this.gate)
                {
                    this.pendingCommitCleanup = deferredCleanup;
                }

                ExceptionDispatchInfo.Capture(unknownOutcome).Throw();
            }

            if (
                commitTask is not null
                && commitTask.IsFaulted
                && commitTask.Exception is { } aggregate
                && !aggregate.InnerExceptions.Contains(failure)
            )
            {
                PersistenceDiagnostics.ReportCleanupFailure(
                    "deferred commit completion",
                    aggregate.GetBaseException()
                );
            }

            await RunCleanupPreservingAsync(
                unknownOutcome,
                token => this.session.DisposeTransactionAsync(token)
            );
            ExceptionDispatchInfo.Capture(unknownOutcome).Throw();
        }

        lock (this.gate)
        {
            this.activeTransaction = null;
            transaction.MarkCompleted();
        }
        try
        {
            using var disposalTimeout = new CancellationTokenSource(
                cleanupTimeout,
                this.timeProvider
            );
            await this
                .session.DisposeTransactionAsync(disposalTimeout.Token)
                .WaitAsync(disposalTimeout.Token);
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            PersistenceDiagnostics.ReportCleanupFailure("post-commit session cleanup", failure);
        }

        return true;
    }

    private async Task RollbackCleanCoreAsync(
        TransactionHandle transaction,
        CancellationToken cancellationToken
    )
    {
        CheckAccess(callbackInternal: false);
        EnsureActive(transaction);
        bool dirty;
        try
        {
            lock (this.gate)
            {
                dirty =
                    this.poisoned
                    || this.session.HasQueryFault
                    || this.activeTransactionFlushed
                    || this.session.HasPendingChanges;
            }
        }
        catch (Exception failure)
        {
            await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            throw;
        }

        if (dirty)
        {
            var failure = new InvalidOperationException(
                "Cannot cleanly roll back a transaction with pending or flushed changes, or after a fault."
            );
            await RollbackTransactionPreservingAsync(transaction, failure, poison: true);
            throw failure;
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var rollbackTimeout = new CancellationTokenSource(
                cleanupTimeout,
                this.timeProvider
            );
            await this
                .session.RollbackAsync(rollbackTimeout.Token)
                .WaitAsync(rollbackTimeout.Token);
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
                this.activeTransaction = null;
                this.activeTransactionFlushed = false;
                transaction.MarkCompleted();
            }

            await RunCleanupPreservingAsync(
                failure,
                token => this.session.DisposeTransactionAsync(token)
            );
            throw;
        }

        lock (this.gate)
        {
            this.activeTransaction = null;
            this.activeTransactionFlushed = false;
            transaction.MarkCompleted();
        }

        try
        {
            using var disposalTimeout = new CancellationTokenSource(
                cleanupTimeout,
                this.timeProvider
            );
            await this
                .session.DisposeTransactionAsync(disposalTimeout.Token)
                .WaitAsync(disposalTimeout.Token);
        }
        catch
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            throw;
        }
    }

    private async Task DisposeTransactionAsync(TransactionHandle transaction)
    {
        EnterCleanupOperation();
        try
        {
            EnsureActive(transaction);
            await RollbackTransactionBestEffortAsync(
                transaction,
                "uncommitted transaction disposal"
            );
        }
        finally
        {
            ExitOperation();
        }
    }

    private void EnterCleanupOperation()
    {
        lock (this.gate)
        {
            if (this.disposed)
            {
                throw new ObjectDisposedException(nameof(EfUnitOfWork));
            }

            if (this.busy || this.callbackActive)
            {
                throw new InvalidOperationException("The Unit of Work is already in use.");
            }

            this.busy = true;
        }
    }

    private async Task RollbackTransactionPreservingAsync(
        TransactionHandle transaction,
        Exception primaryFailure,
        bool poison
    )
    {
        lock (this.gate)
        {
            if (poison)
            {
                this.poisoned = true;
            }

            if (ReferenceEquals(this.activeTransaction, transaction))
            {
                this.activeTransaction = null;
            }

            transaction.MarkCompleted();
        }
        await RunCleanupPreservingAsync(primaryFailure, token => this.session.RollbackAsync(token));
        await RunCleanupPreservingAsync(
            primaryFailure,
            token => this.session.DisposeTransactionAsync(token)
        );
    }

    private async Task RollbackTransactionBestEffortAsync(
        TransactionHandle transaction,
        string operation
    )
    {
        lock (this.gate)
        {
            this.poisoned = true;
            if (ReferenceEquals(this.activeTransaction, transaction))
            {
                this.activeTransaction = null;
            }

            transaction.MarkCompleted();
        }
        var failures = new List<Exception>();
        await RunCleanupCollectingAsync(failures, token => this.session.RollbackAsync(token));
        await RunCleanupCollectingAsync(
            failures,
            token => this.session.DisposeTransactionAsync(token)
        );
        foreach (var failure in failures)
        {
            PersistenceDiagnostics.ReportCleanupFailure(operation, failure);
        }
    }

    private async Task RunCleanupPreservingAsync(
        Exception primaryFailure,
        Func<CancellationToken, Task> action
    )
    {
        try
        {
            using var timeout = new CancellationTokenSource(cleanupTimeout, this.timeProvider);
            await action(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private async Task RunCleanupCollectingAsync(
        List<Exception> failures,
        Func<CancellationToken, Task> action
    )
    {
        try
        {
            using var timeout = new CancellationTokenSource(cleanupTimeout, this.timeProvider);
            await action(timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            failures.Add(failure);
        }
    }

    private async Task DisposeSessionBestEffortAsync()
    {
        CommitCleanup? deferredCleanup;
        lock (this.gate)
        {
            deferredCleanup = this.pendingCommitCleanup;
        }

        if (deferredCleanup is not null)
        {
            await deferredCleanup.DisposeSessionOrDeferAsync();
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(cleanupTimeout, this.timeProvider);
            await this.session.DisposeAsync().AsTask().WaitAsync(timeout.Token);
        }
        catch (Exception failure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            PersistenceDiagnostics.ReportCleanupFailure("Unit of Work session disposal", failure);
        }
    }

    private async Task DisposeSessionPreservingAsync(Exception primaryFailure)
    {
        CommitCleanup? deferredCleanup;
        lock (this.gate)
        {
            deferredCleanup = this.pendingCommitCleanup;
        }

        if (deferredCleanup is not null)
        {
            await deferredCleanup.DisposeSessionOrDeferAsync();
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(cleanupTimeout, this.timeProvider);
            await this.session.DisposeAsync().AsTask().WaitAsync(timeout.Token);
        }
        catch (Exception cleanupFailure)
        {
            lock (this.gate)
            {
                this.poisoned = true;
            }

            AttachCleanupFailure(primaryFailure, cleanupFailure);
        }
    }

    private void EnterOperation()
    {
        lock (this.gate)
        {
            ThrowIfUnavailable();
            if (this.busy || this.callbackActive || this.callbackUsed)
            {
                throw new InvalidOperationException(
                    "The Unit of Work is already in use or its callback adapter has completed."
                );
            }

            this.busy = true;
        }
    }

    private void ExitOperation()
    {
        lock (this.gate)
        {
            this.busy = false;
        }
    }

    private void CheckAccess(bool callbackInternal)
    {
        lock (this.gate)
        {
            ThrowIfUnavailable();
            if (this.callbackActive && !callbackInternal)
            {
                throw new InvalidOperationException(
                    "The callback Unit of Work operation is active."
                );
            }
        }
    }

    private void EnsureActive(TransactionHandle transaction)
    {
        if (!ReferenceEquals(this.activeTransaction, transaction) || transaction.IsCompleted)
        {
            throw new InvalidOperationException("The transaction is no longer active.");
        }
    }

    private void ThrowIfUnavailable()
    {
        if (this.disposed)
        {
            throw new ObjectDisposedException(nameof(EfUnitOfWork));
        }

        if (this.poisoned || this.session.HasQueryFault)
        {
            throw new InvalidOperationException(
                "The Unit of Work has failed and cannot be reused."
            );
        }
    }

    internal const string PersistenceCleanupFailureDataKey = "PersistenceCleanupFailure";

    internal static bool HasCleanupFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data.Contains(PersistenceCleanupFailureDataKey)
            && exception.Data[PersistenceCleanupFailureDataKey] is not null;
    }

    private static void AttachCleanupFailure(Exception primaryFailure, Exception cleanupFailure)
    {
        if (primaryFailure.Data[PersistenceCleanupFailureDataKey] is List<Exception> failures)
        {
            failures.Add(cleanupFailure);
        }
        else if (primaryFailure.Data[PersistenceCleanupFailureDataKey] is Exception previousFailure)
        {
            primaryFailure.Data[PersistenceCleanupFailureDataKey] = new List<Exception>
            {
                previousFailure,
                cleanupFailure,
            };
        }
        else
        {
            primaryFailure.Data[PersistenceCleanupFailureDataKey] = cleanupFailure;
        }
    }

    private sealed class TransactionHandle(EfUnitOfWork owner) : IUnitOfWorkTransaction
    {
        private int completed;
        public bool IsCompleted => Volatile.Read(ref this.completed) != 0;

        public void MarkCompleted() => Interlocked.Exchange(ref this.completed, 1);

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            owner.EnterOperation();
            return CommitAsyncCore(cancellationToken);
        }

        private async Task CommitAsyncCore(CancellationToken cancellationToken)
        {
            try
            {
                await owner.CommitCoreAsync(this, cancellationToken, callbackInternal: false);
            }
            finally
            {
                owner.ExitOperation();
            }
        }

        public Task<bool> TryCommitBeforeAsync(
            DateTimeOffset expiresAtUtc,
            TimeProvider timeProvider,
            CancellationToken cancellationToken = default
        )
        {
            ArgumentNullException.ThrowIfNull(timeProvider);
            owner.EnterOperation();
            return TryCommitBeforeAsyncCore(expiresAtUtc, timeProvider, cancellationToken);
        }

        private async Task<bool> TryCommitBeforeAsyncCore(
            DateTimeOffset expiresAtUtc,
            TimeProvider timeProvider,
            CancellationToken cancellationToken
        )
        {
            try
            {
                return await owner.CommitCoreAsync(
                    this,
                    cancellationToken,
                    callbackInternal: false,
                    expiresAtUtc: expiresAtUtc,
                    expiryClock: timeProvider
                );
            }
            finally
            {
                owner.ExitOperation();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (IsCompleted)
            {
                return;
            }

            await owner.DisposeTransactionAsync(this);
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            owner.EnterOperation();
            return RollbackCleanAsyncCore(cancellationToken);
        }

        private async Task RollbackCleanAsyncCore(CancellationToken cancellationToken)
        {
            try
            {
                await owner.RollbackCleanCoreAsync(this, cancellationToken);
            }
            finally
            {
                owner.ExitOperation();
            }
        }
    }

    private sealed class UnitOfWorkScope(EfUnitOfWork owner) : IUnitOfWorkScope
    {
        private int active = 1;
        private int flushing;
        private Exception? firstFailure;
        public Exception? FirstFailure => Volatile.Read(ref this.firstFailure);

        public async Task FlushAsync(CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref this.active) == 0)
            {
                throw new InvalidOperationException("The Unit of Work scope is no longer active.");
            }

            if (Interlocked.CompareExchange(ref this.flushing, 1, 0) != 0)
            {
                throw new InvalidOperationException(
                    "Overlapping Unit of Work flushes are not supported."
                );
            }

            if (FirstFailure is not null)
            {
                Interlocked.Exchange(ref this.flushing, 0);
                throw new InvalidOperationException("The Unit of Work scope has already failed.");
            }
            try
            {
                await owner.SaveCoreAsync(cancellationToken, callbackInternal: true);
            }
            catch (Exception failure)
            {
                Interlocked.CompareExchange(ref this.firstFailure, failure, null);
                throw;
            }
            finally
            {
                Interlocked.Exchange(ref this.flushing, 0);
            }
        }

        public void ThrowIfFaulted()
        {
            if (FirstFailure is { } failure)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        public void Close() => Interlocked.Exchange(ref this.active, 0);
    }
}
