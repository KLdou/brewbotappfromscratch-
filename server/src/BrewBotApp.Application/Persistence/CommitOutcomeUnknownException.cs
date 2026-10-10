namespace BrewBotApp.Application.Persistence;

public sealed class CommitOutcomeUnknownException : Exception
{
    public CommitOutcomeUnknownException(Exception innerException)
        : base(
            "The database commit outcome is unknown; do not retry automatically.",
            innerException
        ) { }
}
