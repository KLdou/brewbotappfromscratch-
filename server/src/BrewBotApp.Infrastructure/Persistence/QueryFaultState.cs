namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class QueryFaultState
{
    private readonly object _gate = new();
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

    internal void RecordFailure(Exception? failure)
    {
        lock (_gate)
        {
            _isFaulted = true;
            _firstFailure ??= failure;
        }
    }
}
