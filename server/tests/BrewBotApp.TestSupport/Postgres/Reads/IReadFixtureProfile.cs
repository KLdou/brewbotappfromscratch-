using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IReadFixtureProfile
{
    string Id { get; }

    ReadDatabaseManifest LoadExpectedManifest();

    ReadDatabaseManifest CreateCurrentManifest(
        string schemaSha256,
        IEnumerable<string> migrations,
        IEnumerable<ReadTableManifest> tables
    );

    Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    );
}
