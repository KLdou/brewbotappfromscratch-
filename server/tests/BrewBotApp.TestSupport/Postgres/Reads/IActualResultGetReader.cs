namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IActualResultGetReader
{
    Task<ReadDatabaseIdentity> ValidateAsync(
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
        CancellationToken cancellationToken = default
    );
}
