namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IReadTestDatabaseProvisioner
{
    Task<ReadDatabaseIdentity> PrepareAsync(
        bool refresh,
        CancellationToken cancellationToken = default
    );
}
