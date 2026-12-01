using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class BrewMeasurementReadFixtureProfile : IReadFixtureProfile
{
    public string Id => ReadFixtureProfiles.BrewMeasurementId;

    public ReadDatabaseManifest LoadExpectedManifest()
    {
        var expected = LoadCandidateSnapshot();
        var generated = this.GenerateCurrentExpectedManifest();
        if (!expected.Matches(generated, out _))
        {
            throw new InvalidOperationException("The BrewMeasurement fixture snapshot is stale.");
        }
        return expected;
    }

    public ReadDatabaseManifest CreateCurrentManifest(
        string schemaSha256,
        IEnumerable<string> migrations,
        IEnumerable<ReadTableManifest> tables
    )
    {
        ArgumentNullException.ThrowIfNull(schemaSha256);
        ArgumentNullException.ThrowIfNull(migrations);
        ArgumentNullException.ThrowIfNull(tables);
        var values = tables.ToArray();
        var baseline = ReadDatabaseManifest.LoadDefault();
        var currentBaselineSources = ReadDatabaseManifest.CreateCurrent(
            schemaSha256,
            baseline.FixtureSha256,
            baseline.Tables
        );
        return ReadDatabaseManifest.Create(
            1,
            schemaSha256,
            migrations,
            ReadDatabaseManifest.ComputeFixtureSha256(values),
            values
        ) with
        {
            MigrationSourceSha256 = currentBaselineSources.MigrationSourceSha256,
            FixtureSourceSha256 = ReadFixtureProfileSourceFingerprint.ComputeCurrent(
                this.Id,
                currentBaselineSources.FixtureSourceSha256
            ),
        };
    }

    public async Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        ArgumentNullException.ThrowIfNull(connection);

        var predecessorTables =
            await new BrewSessionDetailReadFixtureProfile().ComputeLiveTableManifestsAsync(
                connection,
                cancellationToken
            );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(connection, contextOwnsConnection: false)
            .Options;
        using var context = new BrewBotDbContext(options);
        var operations = await BrewSessionDetailFixtureQueries
            .Operations(context)
            .ToListAsync(cancellationToken);
        var measurements = await BrewMeasurementFixtureQueries
            .Measurements(context)
            .ToListAsync(cancellationToken);
        var revisions = await BrewMeasurementFixtureQueries
            .Revisions(context)
            .ToListAsync(cancellationToken);
        var corrections = await BrewMeasurementFixtureQueries
            .Corrections(context)
            .ToListAsync(cancellationToken);
        var selections = await BrewMeasurementFixtureQueries
            .Selections(context)
            .ToListAsync(cancellationToken);

        return BrewMeasurementFixtureProfileData.Compose(
            predecessorTables,
            operations,
            measurements,
            revisions,
            corrections,
            selections
        );
    }

    internal ReadDatabaseManifest GenerateCurrentExpectedManifest()
    {
        var baseline = ReadDatabaseManifest.LoadDefault();
        var tables = BrewMeasurementFixtureProfileData.ComputeTableManifests();
        return this.CreateCurrentManifest(baseline.SchemaSha256, baseline.Migrations, tables);
    }

    private static ReadDatabaseManifest LoadCandidateSnapshot()
    {
        var fileName = ReadFixtureProfiles.GetManifestFileName(
            ReadFixtureProfiles.BrewMeasurementId
        );
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reads", fileName),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                fileName
            ),
        };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return ReadDatabaseManifest.FromJson(File.ReadAllText(path));
            }
        }
        throw new FileNotFoundException("Could not find brew-measurement-fixtures.manifest.json.");
    }
}
