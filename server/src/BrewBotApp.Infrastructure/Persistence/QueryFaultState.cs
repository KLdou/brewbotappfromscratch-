namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class QueryFaultState
{
    private readonly object _gate = new();
    private readonly HashSet<Guid> _activeReaderCommandIds = [];
    private bool _isFaulted;
    private Exception? _firstFailure;

    internal bool IsFaulted
    {
        get
        {
            lock (_gate)
            {
                return _isFaulted;
            }
        }
    }

    internal Exception? FirstFailure
    {
        get
        {
            lock (_gate)
            {
                return _firstFailure;
            }
        }
    }

    internal bool HasActiveReader
    {
        get
        {
            lock (_gate)
            {
                return _activeReaderCommandIds.Count > 0;
            }
        }
    }

    internal void RecordFailure(Exception? failure)
    {
        lock (_gate)
        {
            _isFaulted = true;
            _firstFailure ??= failure;
        }
    }

    internal void ReaderOpened(Guid commandId)
    {
        lock (_gate)
        {
            _activeReaderCommandIds.Add(commandId);
        }
    }

    internal void ReaderClosed(Guid commandId)
    {
        lock (_gate)
        {
            _activeReaderCommandIds.Remove(commandId);
        }
    }
}
