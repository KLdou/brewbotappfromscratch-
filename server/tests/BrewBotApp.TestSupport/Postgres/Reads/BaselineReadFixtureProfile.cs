using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class BaselineReadFixtureProfile : IReadFixtureProfile
{
    public string Id => ReadFixtureProfiles.BaselineId;

    public ReadDatabaseManifest LoadExpectedManifest() => ReadDatabaseManifest.LoadDefault();

    public ReadDatabaseManifest CreateCurrentManifest(
        string schemaSha256,
        IEnumerable<string> migrations,
        IEnumerable<ReadTableManifest> tables
    )
    {
        ArgumentNullException.ThrowIfNull(migrations);
        ArgumentNullException.ThrowIfNull(tables);
        var manifest = ReadDatabaseManifest.CreateCurrent(
            schemaSha256,
            ReadDatabaseManifest.ComputeFixtureSha256(tables),
            tables
        );
        return manifest with
        {
            Migrations = migrations.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
        };
    }

    public Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IReadOnlyList<ReadTableManifest>>(cancellationToken);
        }
        ArgumentNullException.ThrowIfNull(connection);
        return ReadFixtureData.ComputeLiveTableManifestsAsync(connection, cancellationToken);
    }
}
