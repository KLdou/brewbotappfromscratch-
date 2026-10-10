using System.Data.Common;
using System.IO;
using System.Runtime.CompilerServices;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

public sealed class QueryFaultObservationTests
{
    [Fact]
    public void Contexts_sharing_options_receive_independent_fault_state()
    {
        var callerInterceptor = new TestCallerCommandInterceptor();
        var callerLogger = new RecordingFilterLogger(acceptQueryIteration: true);

        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=dummy;Username=test;Password=test")
            .AddInterceptors(callerInterceptor);

        var callerExt = (
            builder.Options.FindExtension<CoreOptionsExtension>() ?? new CoreOptionsExtension()
        ).WithDbContextLogger(callerLogger);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(callerExt);
        var options = builder.Options;

        using var ctx1 = new BrewBotDbContext(options);
        using var ctx2 = new BrewBotDbContext(options);

        // Force actual EF OnConfiguring execution
        _ = ctx1.Model;
        _ = ctx2.Model;

        Assert.NotNull(ctx1.QueryFaultState);
        Assert.NotNull(ctx2.QueryFaultState);
        Assert.NotSame(ctx1.QueryFaultState, ctx2.QueryFaultState);

        var opt1 = ctx1.GetService<IDbContextOptions>();
        var opt2 = ctx2.GetService<IDbContextOptions>();
        var coreExt1 = opt1.FindExtension<CoreOptionsExtension>();
        var coreExt2 = opt2.FindExtension<CoreOptionsExtension>();

        Assert.NotNull(coreExt1?.DbContextLogger);
        Assert.NotNull(coreExt2?.DbContextLogger);
        Assert.IsType<QueryFaultDbContextLogger>(coreExt1.DbContextLogger);
        Assert.IsType<QueryFaultDbContextLogger>(coreExt2.DbContextLogger);
        Assert.NotSame(coreExt1.DbContextLogger, coreExt2.DbContextLogger);

        // Caller interceptors are preserved on both
        var interceptors1 = coreExt1.Interceptors?.ToArray() ?? [];
        var interceptors2 = coreExt2.Interceptors?.ToArray() ?? [];
        Assert.Contains(callerInterceptor, interceptors1);
        Assert.Contains(callerInterceptor, interceptors2);

        // Fault attribution on ctx1 only
        var faultInterceptor1 = interceptors1.OfType<QueryFaultCommandInterceptor>().Single();
        var failure = new NpgsqlException("test connection drop");
        faultInterceptor1.CommandFailed(new NpgsqlCommand(), CreateCommandErrorEventData(failure));

        Assert.True(ctx1.QueryFaultState.IsFaulted);
        Assert.Same(failure, ctx1.QueryFaultState.FirstFailure);
        Assert.False(ctx2.QueryFaultState.IsFaulted);
        Assert.Null(ctx2.QueryFaultState.FirstFailure);
    }

    [Fact]
    public async Task Di_scopes_receive_independent_fault_state_and_preserve_caller_options()
    {
        var callerInterceptor = new TestCallerCommandInterceptor();
        var callerLogger = new RecordingFilterLogger(acceptQueryIteration: true);

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<BrewBotDbContext>(builder =>
        {
            builder.UseNpgsql("Host=localhost;Database=dummy;Username=test;Password=test");
            builder.AddInterceptors(callerInterceptor);
            var callerExt = (
                builder.Options.FindExtension<CoreOptionsExtension>() ?? new CoreOptionsExtension()
            ).WithDbContextLogger(callerLogger);
            ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(callerExt);
        });
        services.AddScoped<EfUnitOfWorkSession>(provider => new EfUnitOfWorkSession(
            provider.GetRequiredService<BrewBotDbContext>()
        ));
        services.AddScoped<IUnitOfWork>(provider => new EfUnitOfWork(
            provider.GetRequiredService<EfUnitOfWorkSession>(),
            provider.GetRequiredService<TimeProvider>()
        ));

        await using var provider = services.BuildServiceProvider(validateScopes: true);

        await using var scopeA = provider.CreateAsyncScope();
        await using var scopeB = provider.CreateAsyncScope();

        var ctxA = scopeA.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var ctxB = scopeB.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var uowA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var uowB = scopeB.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Force actual EF OnConfiguring execution
        _ = ctxA.Model;
        _ = ctxB.Model;

        Assert.NotNull(ctxA.QueryFaultState);
        Assert.NotNull(ctxB.QueryFaultState);
        Assert.NotSame(ctxA.QueryFaultState, ctxB.QueryFaultState);

        var optA = ctxA.GetService<IDbContextOptions>();
        var optB = ctxB.GetService<IDbContextOptions>();
        var coreExtA = optA.FindExtension<CoreOptionsExtension>();
        var coreExtB = optB.FindExtension<CoreOptionsExtension>();

        Assert.NotNull(coreExtA?.DbContextLogger);
        Assert.NotNull(coreExtB?.DbContextLogger);
        Assert.IsType<QueryFaultDbContextLogger>(coreExtA.DbContextLogger);
        Assert.IsType<QueryFaultDbContextLogger>(coreExtB.DbContextLogger);
        Assert.NotSame(coreExtA.DbContextLogger, coreExtB.DbContextLogger);

        // Caller interceptors are preserved on both
        var interceptorsA = coreExtA.Interceptors?.ToArray() ?? [];
        var interceptorsB = coreExtB.Interceptors?.ToArray() ?? [];
        Assert.Contains(callerInterceptor, interceptorsA);
        Assert.Contains(callerInterceptor, interceptorsB);

        // Fault attribution on ctxA only via installed observer
        var faultInterceptorA = interceptorsA.OfType<QueryFaultCommandInterceptor>().Single();
        var failure = new NpgsqlException("test connection drop");
        faultInterceptorA.CommandFailed(new NpgsqlCommand(), CreateCommandErrorEventData(failure));

        Assert.True(ctxA.QueryFaultState.IsFaulted);
        Assert.Same(failure, ctxA.QueryFaultState.FirstFailure);
        Assert.False(ctxB.QueryFaultState.IsFaulted);
        Assert.Null(ctxB.QueryFaultState.FirstFailure);

        // Scope A UnitOfWork rejects operations, while Scope B remains healthy
        Assert.Throws<InvalidOperationException>(() => uowA.GetTable<CanonicalIngredientRow>());
        Assert.NotNull(uowB.GetTable<CanonicalIngredientRow>());
    }

    [Fact]
    public void Observer_forced_events_do_not_bypass_inner_logger_rejected_filters()
    {
        var state = new QueryFaultState();
        var innerLogger = new RecordingFilterLogger(acceptQueryIteration: false);
        var logger = new QueryFaultDbContextLogger(state, innerLogger);

        Assert.True(logger.ShouldLog(CoreEventId.QueryIterationFailed, LogLevel.Error));

        var exception = new IOException("transport failure");
        var eventData = CreateTypeErrorEventData(CoreEventId.QueryIterationFailed, exception);

        logger.Log(eventData);

        Assert.True(state.IsFaulted);
        Assert.Same(exception, state.FirstFailure);
        Assert.Empty(innerLogger.LoggedEvents);
    }

    [Fact]
    public void Inner_logger_receives_events_accepted_by_its_filters()
    {
        var state = new QueryFaultState();
        var innerLogger = new RecordingFilterLogger(acceptQueryIteration: true);
        var logger = new QueryFaultDbContextLogger(state, innerLogger);

        var exception = new IOException("transport failure");
        var eventData = CreateTypeErrorEventData(CoreEventId.QueryIterationFailed, exception);

        logger.Log(eventData);

        Assert.True(state.IsFaulted);
        Assert.Single(innerLogger.LoggedEvents);
        Assert.Equal(CoreEventId.QueryIterationFailed.Id, innerLogger.LoggedEvents[0].EventId.Id);
    }

    [Fact]
    public void Query_iteration_failed_classifies_relevant_failures_and_ignores_client_exceptions()
    {
        var state = new QueryFaultState();
        var logger = new QueryFaultDbContextLogger(state, innerLogger: null);

        var clientException = new InvalidOperationException("LINQ translation error");
        var clientEventData = CreateTypeErrorEventData(
            CoreEventId.QueryIterationFailed,
            clientException
        );

        logger.Log(clientEventData);
        Assert.False(state.IsFaulted);
        Assert.Null(state.FirstFailure);

        var timeoutException = new TimeoutException("Database connection timeout");
        var timeoutEventData = CreateTypeErrorEventData(
            CoreEventId.QueryIterationFailed,
            timeoutException
        );

        logger.Log(timeoutEventData);
        Assert.True(state.IsFaulted);
        Assert.Same(timeoutException, state.FirstFailure);
    }

    [Fact]
    public async Task Pre_cancelled_token_at_command_entry_suppresses_cancellation_fault()
    {
        var state = new QueryFaultState();
        var interceptor = new QueryFaultCommandInterceptor(state);

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var commandId = Guid.NewGuid();
        var eventData = CreateCommandEventData(command, connection, commandId);

        using var preCancelledCts = new CancellationTokenSource();
        preCancelledCts.Cancel();

        await interceptor.ReaderExecutingAsync(command, eventData, default, preCancelledCts.Token);
        await interceptor.CommandCanceledAsync(
            command,
            CreateCommandEndEventData(command, connection, commandId),
            preCancelledCts.Token
        );

        Assert.False(state.IsFaulted);
    }

    [Fact]
    public async Task Active_in_flight_cancellation_conservatively_faults_state()
    {
        var state = new QueryFaultState();
        var interceptor = new QueryFaultCommandInterceptor(state);

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var commandId = Guid.NewGuid();
        var eventData = CreateCommandEventData(command, connection, commandId);

        using var activeCts = new CancellationTokenSource();

        await interceptor.ReaderExecutingAsync(command, eventData, default, activeCts.Token);
        await interceptor.CommandCanceledAsync(
            command,
            CreateCommandEndEventData(command, connection, commandId),
            activeCts.Token
        );

        Assert.True(state.IsFaulted);
        Assert.Null(state.FirstFailure);
    }

    [Fact]
    public void Observers_hold_weak_references_and_do_not_prevent_garbage_collection()
    {
        var (interceptor, logger, weakState) = CreateObserversInScope();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weakState.TryGetTarget(out _));

        GC.KeepAlive(interceptor);
        GC.KeepAlive(logger);
    }

    [Fact]
    public async Task Active_reader_state_tracked_by_command_interceptor_callbacks_with_idempotent_closure()
    {
        var state = new QueryFaultState();
        var interceptor = new QueryFaultCommandInterceptor(state);

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var commandId = Guid.NewGuid();

        Assert.False(state.HasActiveReader);

        // Async reader executed
        var executedData = CreateCommandExecutedEventData(command, connection, commandId);
        await interceptor.ReaderExecutedAsync(command, executedData, null!, CancellationToken.None);
        Assert.True(state.HasActiveReader);

        // Closing removes reader ID
        var closingData = CreateDataReaderClosingEventData(command, commandId);
        await interceptor.DataReaderClosingAsync(command, closingData, default);
        Assert.False(state.HasActiveReader);

        // Idempotent duplicate closing and disposing
        interceptor.DataReaderClosing(command, closingData, default);
        Assert.False(state.HasActiveReader);

        var disposingData = CreateDataReaderDisposingEventData(command, commandId);
        interceptor.DataReaderDisposing(command, disposingData, default);
        Assert.False(state.HasActiveReader);

        // Sync reader executed then disposed
        interceptor.ReaderExecuted(command, executedData, null!);
        Assert.True(state.HasActiveReader);

        interceptor.DataReaderDisposing(command, disposingData, default);
        Assert.False(state.HasActiveReader);
    }

    [Fact]
    public void Query_canceled_only_faults_when_reader_is_active_and_composes_with_inner_logger()
    {
        var state = new QueryFaultState();
        var innerLogger = new RecordingFilterLogger(
            acceptQueryIteration: true,
            acceptQueryCanceled: false
        );
        var logger = new QueryFaultDbContextLogger(state, innerLogger);

        // ShouldLog is true for QueryCanceled regardless of inner logger filter
        Assert.True(logger.ShouldLog(CoreEventId.QueryCanceled, LogLevel.Information));

        var genericData = CreateGenericEventData(CoreEventId.QueryCanceled);
        var typedData = CreateDbContextTypeEventData(CoreEventId.QueryCanceled);

        // 1. Without active reader, QueryCanceled does not fault state (neither generic nor typed)
        Assert.False(state.HasActiveReader);
        logger.Log(genericData);
        Assert.False(state.IsFaulted);
        logger.Log(typedData);
        Assert.False(state.IsFaulted);
        Assert.Empty(innerLogger.LoggedEvents);

        // 2. With active reader, generic EventData CANNOT fault the state (untyped negative control)
        var commandId = Guid.NewGuid();
        state.ReaderOpened(commandId);
        Assert.True(state.HasActiveReader);

        logger.Log(genericData);
        Assert.False(state.IsFaulted, "Generic untyped EventData must not fault state");

        // 3. With active reader, typed DbContextTypeEventData DOES fault the state
        logger.Log(typedData);
        Assert.True(state.IsFaulted);
        Assert.Null(state.FirstFailure);

        // 4. Inner logger receives event when its filter allows it
        var acceptingInnerLogger = new RecordingFilterLogger(
            acceptQueryIteration: true,
            acceptQueryCanceled: true
        );
        var acceptingLogger = new QueryFaultDbContextLogger(
            new QueryFaultState(),
            acceptingInnerLogger
        );
        acceptingLogger.Log(typedData);
        Assert.Single(acceptingInnerLogger.LoggedEvents);
        Assert.Equal(CoreEventId.QueryCanceled.Id, acceptingInnerLogger.LoggedEvents[0].EventId.Id);
    }

    [Fact]
    public async Task Pre_cancelled_query_after_closed_earlier_reader_does_not_fault()
    {
        var state = new QueryFaultState();
        var interceptor = new QueryFaultCommandInterceptor(state);
        var logger = new QueryFaultDbContextLogger(state, innerLogger: null);

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var earlierCommandId = Guid.NewGuid();

        // 1. Earlier query executes and closes cleanly
        var earlierExecData = CreateCommandExecutedEventData(command, connection, earlierCommandId);
        await interceptor.ReaderExecutedAsync(
            command,
            earlierExecData,
            null!,
            CancellationToken.None
        );
        Assert.True(state.HasActiveReader);

        var earlierCloseData = CreateDataReaderClosingEventData(command, earlierCommandId);
        await interceptor.DataReaderClosingAsync(command, earlierCloseData, default);
        Assert.False(state.HasActiveReader);
        Assert.False(state.IsFaulted);

        // 2. Pre-cancelled query enters and is canceled
        var laterCommandId = Guid.NewGuid();
        using var preCancelledCts = new CancellationTokenSource();
        preCancelledCts.Cancel();

        var laterExecutingData = CreateCommandEventData(command, connection, laterCommandId);
        await interceptor.ReaderExecutingAsync(
            command,
            laterExecutingData,
            default,
            preCancelledCts.Token
        );

        var laterEndData = CreateCommandEndEventData(command, connection, laterCommandId);
        await interceptor.CommandCanceledAsync(command, laterEndData, preCancelledCts.Token);

        // If EF Core also logs QueryCanceled during pre-cancelled acquisition, state has no active reader so it does not fault even with typed data
        logger.Log(CreateDbContextTypeEventData(CoreEventId.QueryCanceled));

        Assert.False(state.HasActiveReader);
        Assert.False(state.IsFaulted);
    }

    [Fact]
    public void Installed_observers_on_shared_options_track_active_reader_and_cancel_fault_with_isolation()
    {
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            "Host=localhost;Database=dummy;Username=test;Password=test"
        );
        var options = builder.Options;

        using var ctx1 = new BrewBotDbContext(options);
        using var ctx2 = new BrewBotDbContext(options);

        // Force EF initialization
        _ = ctx1.Model;
        _ = ctx2.Model;

        var opt1 = ctx1.GetService<IDbContextOptions>();
        var opt2 = ctx2.GetService<IDbContextOptions>();
        var coreExt1 = opt1.FindExtension<CoreOptionsExtension>()!;
        var coreExt2 = opt2.FindExtension<CoreOptionsExtension>()!;

        var interceptor1 = coreExt1.Interceptors!.OfType<QueryFaultCommandInterceptor>().Single();
        var interceptor2 = coreExt2.Interceptors!.OfType<QueryFaultCommandInterceptor>().Single();
        var logger1 = (QueryFaultDbContextLogger)coreExt1.DbContextLogger!;
        var logger2 = (QueryFaultDbContextLogger)coreExt2.DbContextLogger!;

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var commandId1 = Guid.NewGuid();

        // 1. Open reader on ctx1
        interceptor1.ReaderExecuted(
            command,
            CreateCommandExecutedEventData(command, connection, commandId1),
            null!
        );
        Assert.True(ctx1.QueryFaultState.HasActiveReader);
        Assert.False(ctx2.QueryFaultState.HasActiveReader);

        // 2. Generic untyped QueryCanceled on ctx1 does NOT fault
        logger1.Log(CreateGenericEventData(CoreEventId.QueryCanceled));
        Assert.False(ctx1.QueryFaultState.IsFaulted);
        Assert.False(ctx2.QueryFaultState.IsFaulted);

        // 3. Typed QueryCanceled on ctx1 DOES fault ctx1, but ctx2 remains completely unaffected
        logger1.Log(CreateDbContextTypeEventData(CoreEventId.QueryCanceled));
        Assert.True(ctx1.QueryFaultState.IsFaulted);
        Assert.False(ctx2.QueryFaultState.IsFaulted);

        // 4. Close reader on ctx1 with idempotent repeat disposal
        interceptor1.DataReaderClosing(
            command,
            CreateDataReaderClosingEventData(command, commandId1),
            default
        );
        Assert.False(ctx1.QueryFaultState.HasActiveReader);
        interceptor1.DataReaderDisposing(
            command,
            CreateDataReaderDisposingEventData(command, commandId1),
            default
        );
        Assert.False(ctx1.QueryFaultState.HasActiveReader);
    }

    [Fact]
    public void Observers_with_collected_state_safely_noop()
    {
        var (interceptor, logger, weakState) = CreateObserversInScope();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weakState.TryGetTarget(out _));

        using var command = new NpgsqlCommand();
        using var connection = new NpgsqlConnection();
        var commandId = Guid.NewGuid();

        // Call all observer hooks with collected target; must not throw
        interceptor.ReaderExecuted(
            command,
            CreateCommandExecutedEventData(command, connection, commandId),
            null!
        );
        interceptor.DataReaderClosing(
            command,
            CreateDataReaderClosingEventData(command, commandId),
            default
        );
        interceptor.DataReaderDisposing(
            command,
            CreateDataReaderDisposingEventData(command, commandId),
            default
        );
        logger.Log(CreateGenericEventData(CoreEventId.QueryCanceled));
    }

    [Fact]
    public async Task Save_begin_commit_and_get_table_reject_observed_query_fault()
    {
        var session = new FaultedSession();
        await using var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        Assert.Throws<InvalidOperationException>(() =>
            unitOfWork.GetTable<CanonicalIngredientRow>()
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.BeginTransactionAsync()
        );
    }

    [Fact]
    public async Task Commit_rejects_query_fault_before_provider_commit_without_unknown_outcome()
    {
        var session = new FaultedAfterBeginSession();
        await using var unitOfWork = new EfUnitOfWork(session, TimeProvider.System);

        var transaction = await unitOfWork.BeginTransactionAsync();
        session.HasQueryFault = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transaction.CommitAsync()
        );
        Assert.Equal("The Unit of Work has failed and cannot be reused.", ex.Message);
        Assert.Equal(0, session.ProviderCommitCalls);

        await transaction.DisposeAsync();
        Assert.Equal(1, session.RollbackCalls);
        Assert.Equal(1, session.DisposeTransactionCalls);

        // Repeat dispose is idempotent
        await transaction.DisposeAsync();
        Assert.Equal(1, session.RollbackCalls);
        Assert.Equal(1, session.DisposeTransactionCalls);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (
        QueryFaultCommandInterceptor,
        QueryFaultDbContextLogger,
        WeakReference<QueryFaultState>
    ) CreateObserversInScope()
    {
        var state = new QueryFaultState();
        var interceptor = new QueryFaultCommandInterceptor(state);
        var logger = new QueryFaultDbContextLogger(state, innerLogger: null);
        var weakRef = new WeakReference<QueryFaultState>(state);
        return (interceptor, logger, weakRef);
    }

    private static DbContextTypeErrorEventData CreateTypeErrorEventData(
        EventId eventId,
        Exception exception
    ) =>
        new(
            new TestEventDefinition(eventId),
            static (_, _) => "Test query error",
            typeof(BrewBotDbContext),
            exception
        );

    private static CommandEventData CreateCommandEventData(
        DbCommand command,
        DbConnection connection,
        Guid commandId
    ) =>
        new(
            new TestEventDefinition(RelationalEventId.CommandExecuting),
            static (_, _) => "Executing",
            connection,
            command,
            "ExecuteReader",
            context: null,
            DbCommandMethod.ExecuteReader,
            commandId,
            Guid.NewGuid(),
            async: true,
            logParameterValues: false,
            DateTimeOffset.UtcNow,
            CommandSource.LinqQuery
        );

    private static CommandEndEventData CreateCommandEndEventData(
        DbCommand command,
        DbConnection connection,
        Guid commandId
    ) =>
        new(
            new TestEventDefinition(RelationalEventId.CommandCanceled),
            static (_, _) => "Canceled",
            connection,
            command,
            "ExecuteReader",
            context: null,
            DbCommandMethod.ExecuteReader,
            commandId,
            Guid.NewGuid(),
            async: true,
            logParameterValues: false,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(10),
            CommandSource.LinqQuery
        );

    private static CommandErrorEventData CreateCommandErrorEventData(Exception exception) =>
        new(
            new TestEventDefinition(RelationalEventId.CommandError),
            static (_, _) => "Failed",
            connection: new NpgsqlConnection(),
            command: new NpgsqlCommand(),
            "ExecuteReader",
            context: null,
            DbCommandMethod.ExecuteReader,
            Guid.NewGuid(),
            Guid.NewGuid(),
            exception,
            async: true,
            logParameterValues: false,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(10),
            CommandSource.LinqQuery
        );

    private static CommandExecutedEventData CreateCommandExecutedEventData(
        DbCommand command,
        DbConnection connection,
        Guid commandId
    ) =>
        new(
            new TestEventDefinition(RelationalEventId.CommandExecuted),
            static (_, _) => "Executed",
            connection,
            command,
            "ExecuteReader",
            context: null,
            DbCommandMethod.ExecuteReader,
            commandId,
            Guid.NewGuid(),
            result: null,
            async: true,
            logParameterValues: false,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(10),
            CommandSource.LinqQuery
        );

    private static DataReaderClosingEventData CreateDataReaderClosingEventData(
        DbCommand command,
        Guid commandId
    ) =>
        new(
            new TestEventDefinition(RelationalEventId.DataReaderClosing),
            static (_, _) => "Closing",
            command,
            null!,
            null,
            commandId,
            Guid.NewGuid(),
            true,
            0,
            0,
            DateTimeOffset.UtcNow
        );

    private static DataReaderDisposingEventData CreateDataReaderDisposingEventData(
        DbCommand command,
        Guid commandId
    ) =>
        new(
            new TestEventDefinition(RelationalEventId.DataReaderDisposing),
            static (_, _) => "Disposing",
            command,
            null!,
            null,
            commandId,
            Guid.NewGuid(),
            0,
            0,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(10)
        );

    private static EventData CreateGenericEventData(EventId eventId) =>
        new(new TestEventDefinition(eventId), static (_, _) => "Generic event");

    private static DbContextTypeEventData CreateDbContextTypeEventData(EventId eventId) =>
        new(
            new TestEventDefinition(eventId),
            static (_, _) => "Typed context event",
            typeof(BrewBotDbContext)
        );

    private sealed class TestCallerCommandInterceptor : DbCommandInterceptor { }

    private sealed class TestLoggingOptions : ILoggingOptions
    {
        public void Initialize(IDbContextOptions options) { }

        public void Validate(IDbContextOptions options) { }

        public bool IsSensitiveDataLoggingEnabled => false;
        public bool IsSensitiveDataLoggingWarned { get; set; }
        public bool DetailedErrorsEnabled => false;
        public WarningsConfiguration WarningsConfiguration => new();

        public bool ShouldWarnForStringEnumValueInJson(Type enumType) => false;
    }

    private sealed class TestEventDefinition(EventId eventId)
        : EventDefinitionBase(new TestLoggingOptions(), eventId, LogLevel.Error, "TestEvent") { }

    private sealed class RecordingFilterLogger(
        bool acceptQueryIteration,
        bool acceptQueryCanceled = true
    ) : IDbContextLogger
    {
        public List<EventData> LoggedEvents { get; } = [];

        public bool ShouldLog(EventId eventId, LogLevel logLevel)
        {
            if (eventId == CoreEventId.QueryIterationFailed)
            {
                return acceptQueryIteration;
            }

            if (eventId == CoreEventId.QueryCanceled)
            {
                return acceptQueryCanceled;
            }

            return true;
        }

        public void Log(EventData eventData)
        {
            LoggedEvents.Add(eventData);
        }
    }

    private sealed class FaultedSession : IUnitOfWorkSession
    {
        public bool HasQueryFault => true;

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

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FaultedAfterBeginSession : IUnitOfWorkSession
    {
        public bool HasQueryFault { get; set; }
        public int ProviderCommitCalls { get; private set; }
        public int RollbackCalls { get; private set; }
        public int DisposeTransactionCalls { get; private set; }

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

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            ProviderCommitCalls++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            RollbackCalls++;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            DisposeTransactionCalls++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
