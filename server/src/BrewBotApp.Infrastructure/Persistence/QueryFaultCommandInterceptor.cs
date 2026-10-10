using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class QueryFaultCommandInterceptor(QueryFaultState state) : DbCommandInterceptor
{
    private readonly WeakReference<QueryFaultState> stateRef = new(state);
    private readonly ConcurrentDictionary<Guid, bool> preCancelledCommands = new();

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            this.preCancelledCommands[eventData.CommandId] = true;
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            this.preCancelledCommands[eventData.CommandId] = true;
        }

        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            this.preCancelledCommands[eventData.CommandId] = true;
        }

        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.ReaderOpened(eventData.CommandId);
        }

        return base.ReaderExecuted(command, eventData, result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.ReaderOpened(eventData.CommandId);
        }

        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult DataReaderClosing(
        DbCommand command,
        DataReaderClosingEventData eventData,
        InterceptionResult result
    )
    {
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.ReaderClosed(eventData.CommandId);
        }

        return base.DataReaderClosing(command, eventData, result);
    }

    public override ValueTask<InterceptionResult> DataReaderClosingAsync(
        DbCommand command,
        DataReaderClosingEventData eventData,
        InterceptionResult result
    )
    {
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.ReaderClosed(eventData.CommandId);
        }

        return base.DataReaderClosingAsync(command, eventData, result);
    }

    public override InterceptionResult DataReaderDisposing(
        DbCommand command,
        DataReaderDisposingEventData eventData,
        InterceptionResult result
    )
    {
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.ReaderClosed(eventData.CommandId);
        }

        return base.DataReaderDisposing(command, eventData, result);
    }

    public override object? ScalarExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        object? result
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        return base.ScalarExecuted(command, eventData, result);
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        object? result,
        CancellationToken cancellationToken = default
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override int NonQueryExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        return base.NonQueryExecuted(command, eventData, result);
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result,
        CancellationToken cancellationToken = default
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        RecordFault(eventData.Exception);
        base.CommandFailed(command, eventData);
    }

    public override Task CommandFailedAsync(
        DbCommand command,
        CommandErrorEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        this.preCancelledCommands.TryRemove(eventData.CommandId, out _);
        RecordFault(eventData.Exception);
        return base.CommandFailedAsync(command, eventData, cancellationToken);
    }

    public override void CommandCanceled(DbCommand command, CommandEndEventData eventData)
    {
        var wasPreCancelled =
            this.preCancelledCommands.TryRemove(eventData.CommandId, out var pre) && pre;
        if (!wasPreCancelled)
        {
            RecordFault(null);
        }

        base.CommandCanceled(command, eventData);
    }

    public override Task CommandCanceledAsync(
        DbCommand command,
        CommandEndEventData eventData,
        CancellationToken cancellationToken = default
    )
    {
        var wasPreCancelled =
            this.preCancelledCommands.TryRemove(eventData.CommandId, out var pre) && pre;
        if (!wasPreCancelled)
        {
            RecordFault(null);
        }

        return base.CommandCanceledAsync(command, eventData, cancellationToken);
    }

    private void RecordFault(Exception? failure)
    {
        if (this.stateRef.TryGetTarget(out var stateTarget))
        {
            stateTarget.RecordFailure(failure);
        }
    }
}
