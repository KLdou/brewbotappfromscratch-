namespace BrewBotApp.Infrastructure.Persistence;

internal sealed class QueryFaultState
{
    private readonly object gate = new();
    private readonly HashSet<Guid> activeReaderCommandIds = [];
    private bool isFaulted;
    private Exception? firstFailure;

    internal bool IsFaulted
    {
        get
        {
            lock (this.gate)
            {
                return this.isFaulted;
            }
        }
    }

    internal Exception? FirstFailure
    {
        get
        {
            lock (this.gate)
            {
                return this.firstFailure;
            }
        }
    }

    internal bool HasActiveReader
    {
        get
        {
            lock (this.gate)
            {
                return this.activeReaderCommandIds.Count > 0;
            }
        }
    }

    internal void RecordFailure(Exception? failure)
    {
        lock (this.gate)
        {
            this.isFaulted = true;
            this.firstFailure ??= failure;
        }
    }

    internal void ReaderOpened(Guid commandId)
    {
        lock (this.gate)
        {
            this.activeReaderCommandIds.Add(commandId);
        }
    }

    internal void ReaderClosed(Guid commandId)
    {
        lock (this.gate)
        {
            this.activeReaderCommandIds.Remove(commandId);
        }
    }
}
