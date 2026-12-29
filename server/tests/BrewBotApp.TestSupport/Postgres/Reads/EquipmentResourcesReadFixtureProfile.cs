using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class EquipmentResourcesReadFixtureProfile : IReadFixtureProfile
{
    private const string expectedSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";

    private static readonly string[] expectedMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public string Id => ReadFixtureProfiles.EquipmentResourcesId;

    public ReadDatabaseManifest LoadExpectedManifest()
    {
        var expected = LoadCandidateSnapshot();
        var generated = this.GenerateCurrentExpectedManifest();
        if (!expected.Matches(generated, out _))
        {
            throw new InvalidOperationException(
                "The EquipmentResources fixture snapshot is stale."
            );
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
            await new SessionAnalysisReadFixtureProfile().ComputeLiveTableManifestsAsync(
                connection,
                cancellationToken
            );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(connection, contextOwnsConnection: false)
            .Options;
        using var context = new BrewBotDbContext(options);
        var userSettings = await EquipmentResourcesFixtureQueries
            .UserSettings(context)
            .ToListAsync(cancellationToken);
        var equipmentUses = await EquipmentResourcesFixtureQueries
            .BrewEquipmentUses(context)
            .ToListAsync(cancellationToken);
        var reservationEvents = await EquipmentResourcesFixtureQueries
            .ReservationEvents(context)
            .ToListAsync(cancellationToken);

        return EquipmentResourcesFixtureProfileData.Compose(
            predecessorTables,
            userSettings,
            equipmentUses,
            reservationEvents
        );
    }

    internal ReadDatabaseManifest GenerateCurrentExpectedManifest()
    {
        var tables = EquipmentResourcesFixtureProfileData.ComputeTableManifests();
        return this.CreateCurrentManifest(expectedSchemaSha256, expectedMigrations, tables);
    }

    private static ReadDatabaseManifest LoadCandidateSnapshot()
    {
        var fileName = ReadFixtureProfiles.GetManifestFileName(
            ReadFixtureProfiles.EquipmentResourcesId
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

        throw new FileNotFoundException(
            "Could not find equipment-resources-fixtures.manifest.json."
        );
    }
}
