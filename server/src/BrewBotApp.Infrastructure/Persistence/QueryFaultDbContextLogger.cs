using System.Data.Common;
using System.IO;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class QueryFaultDbContextLogger(
    QueryFaultState state,
    IDbContextLogger? innerLogger) : IDbContextLogger
{
    private readonly WeakReference<QueryFaultState> _stateRef = new(state);
    private readonly IDbContextLogger? _innerLogger = innerLogger;

    public bool ShouldLog(EventId eventId, LogLevel logLevel)
    {
        if (eventId == CoreEventId.QueryIterationFailed || eventId == CoreEventId.QueryCanceled)
        {
            return true;
        }

        return _innerLogger?.ShouldLog(eventId, logLevel) ?? false;
    }

    public void Log(EventData eventData)
    {
        if (eventData.EventId == CoreEventId.QueryIterationFailed && eventData is DbContextTypeErrorEventData typeErrorData)
        {
            if (IsRelevantFailure(typeErrorData.Exception))
            {
                if (_stateRef.TryGetTarget(out var stateTarget))
                {
                    stateTarget.RecordFailure(typeErrorData.Exception);
                }
            }
        }
        else if (eventData.EventId == CoreEventId.QueryCanceled && eventData is DbContextTypeEventData)
        {
            if (_stateRef.TryGetTarget(out var stateTarget) && stateTarget.HasActiveReader)
            {
                stateTarget.RecordFailure(null);
            }
        }

        if (_innerLogger is not null && _innerLogger.ShouldLog(eventData.EventId, eventData.LogLevel))
        {
            _innerLogger.Log(eventData);
        }
    }

    private static bool IsRelevantFailure(Exception? exception)
    {
        if (exception is null)
        {
            return false;
        }

        return exception is DbException || exception is IOException || exception is TimeoutException;
    }
}
