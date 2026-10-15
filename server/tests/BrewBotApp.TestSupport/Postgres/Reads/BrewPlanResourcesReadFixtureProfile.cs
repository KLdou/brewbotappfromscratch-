using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class BrewPlanResourcesReadFixtureProfile : IReadFixtureProfile
{
    public string Id => ReadFixtureProfiles.BrewPlanResourcesId;

    public ReadDatabaseManifest LoadExpectedManifest()
    {
        var expected = LoadCandidateSnapshot();
        var generated = this.GenerateCurrentExpectedManifest();
        if (!expected.Matches(generated, out _))
        {
            throw new InvalidOperationException(
                "The BrewPlan resources fixture snapshot is stale."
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

        var currentTables = await new BrewPlanReadFixtureProfile().ComputeLiveTableManifestsAsync(
            connection,
            cancellationToken
        );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(connection, contextOwnsConnection: false)
            .Options;
        IReadOnlyList<ReadTableManifest> resourceTables;
        using (var context = new BrewBotDbContext(options))
        {
            var equipment = await BrewPlanResourcesFixtureQueries
                .Equipment(context)
                .ToListAsync(cancellationToken);
            var profiles = await BrewPlanResourcesFixtureQueries
                .WaterProfiles(context)
                .ToListAsync(cancellationToken);
            var waterGroups = await BrewPlanResourcesFixtureQueries
                .WaterGroups(context)
                .ToListAsync(cancellationToken);
            var additions = await BrewPlanResourcesFixtureQueries
                .WaterAdditions(context)
                .ToListAsync(cancellationToken);
            resourceTables =
            [
                ComputeManifest(
                    "brew_plan_equipment",
                    equipment,
                    BrewPlanResourcesFixtureData.EncodeEquipment,
                    row => row.Id
                ),
                ComputeManifest(
                    "water_profile",
                    profiles,
                    BrewPlanResourcesFixtureData.EncodeWaterProfile,
                    row => row.Id
                ),
                ComputeManifest(
                    "brew_plan_water",
                    waterGroups,
                    BrewPlanResourcesFixtureData.EncodeWaterGroup,
                    row => row.Id
                ),
                ComputeManifest(
                    "brew_plan_water_addition",
                    additions,
                    BrewPlanResourcesFixtureData.EncodeWaterAddition,
                    row => row.Id
                ),
            ];
        }

        return currentTables
            .Concat(resourceTables)
            .OrderBy(table => table.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    internal ReadDatabaseManifest GenerateCurrentExpectedManifest()
    {
        var baseline = ReadDatabaseManifest.LoadDefault();
        var tables = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        return this.CreateCurrentManifest(baseline.SchemaSha256, baseline.Migrations, tables);
    }

    private static ReadDatabaseManifest LoadCandidateSnapshot()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                ReadFixtureProfiles.GetManifestFileName(ReadFixtureProfiles.BrewPlanResourcesId)
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                ReadFixtureProfiles.GetManifestFileName(ReadFixtureProfiles.BrewPlanResourcesId)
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
            "Could not find brew-plan-resources-fixtures.manifest.json."
        );
    }

    private static ReadTableManifest ComputeManifest<TRow>(
        string tableName,
        IEnumerable<TRow> rows,
        Func<TRow, string> encode,
        Func<TRow, Guid> id
    )
    {
        var encoded = rows.OrderBy(row => id(row).ToString("D"), StringComparer.Ordinal)
            .Select(encode)
            .ToArray();
        var content = string.Join("\n", encoded);
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, encoded.LongLength, hash);
    }
}
