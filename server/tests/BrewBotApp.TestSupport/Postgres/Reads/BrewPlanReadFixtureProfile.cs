using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed class BrewPlanReadFixtureProfile : IReadFixtureProfile
{
    public string Id => ReadFixtureProfiles.BrewPlanId;

    public ReadDatabaseManifest LoadExpectedManifest()
    {
        var expected = LoadCandidateSnapshot();
        var generated = this.GenerateCurrentExpectedManifest();
        if (!expected.Matches(generated, out _))
        {
            throw new InvalidOperationException("The BrewPlan fixture snapshot is stale.");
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
        var fixtureSha = ReadDatabaseManifest.ComputeFixtureSha256(values);
        return ReadDatabaseManifest.Create(1, schemaSha256, migrations, fixtureSha, values) with
        {
            MigrationSourceSha256 = currentBaselineSources.MigrationSourceSha256,
            FixtureSourceSha256 = ReadFixtureProfileSourceFingerprint.ComputeCurrent(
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

        var baselineTables = await ReadFixtureData.ComputeLiveTableManifestsAsync(
            connection,
            cancellationToken
        );
        var unchangedTables = baselineTables.Where(table =>
            table.TableName
                is not "brew_plan"
                    and not "brew_plan_revision"
                    and not "brew_plan_ingredient"
        );
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(connection, contextOwnsConnection: false)
            .Options;
        IReadOnlyList<ReadTableManifest> planTables;
        using (var context = new BrewBotDbContext(options))
        {
            var plans = await BrewPlanFixtureQueries.Plans(context).ToListAsync(cancellationToken);
            var revisions = await BrewPlanFixtureQueries
                .Revisions(context)
                .ToListAsync(cancellationToken);
            var ingredients = await BrewPlanFixtureQueries
                .Ingredients(context)
                .ToListAsync(cancellationToken);
            var steps = await BrewPlanFixtureQueries.Steps(context).ToListAsync(cancellationToken);
            var sessions = await BrewPlanFixtureQueries
                .Sessions(context)
                .ToListAsync(cancellationToken);
            planTables =
            [
                ComputeManifest("brew_plan", plans.Select(BrewPlanReadFixtureData.EncodeBrewPlan)),
                ComputeManifest(
                    "brew_plan_revision",
                    revisions.Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision)
                ),
                ComputeManifest(
                    "brew_plan_ingredient",
                    ingredients.Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient)
                ),
                ComputeManifest(
                    "brew_plan_step",
                    steps.Select(BrewPlanReadFixtureData.EncodeBrewPlanStep)
                ),
                ComputeManifest(
                    "brew_session",
                    sessions.Select(BrewPlanReadFixtureData.EncodeBrewSession)
                ),
            ];
        }
        return unchangedTables
            .Concat(planTables)
            .OrderBy(table => table.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    internal ReadDatabaseManifest GenerateCurrentExpectedManifest()
    {
        var baseline = ReadDatabaseManifest.LoadDefault();
        var tables = BrewPlanFixtureProfileData.ComputeTableManifests();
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
                ReadFixtureProfiles.GetManifestFileName(ReadFixtureProfiles.BrewPlanId)
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                ReadFixtureProfiles.GetManifestFileName(ReadFixtureProfiles.BrewPlanId)
            ),
        };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return ReadDatabaseManifest.FromJson(File.ReadAllText(path));
            }
        }
        throw new FileNotFoundException("Could not find brew-plan-fixtures.manifest.json.");
    }

    private static ReadTableManifest ComputeManifest(string tableName, IEnumerable<string> rows)
    {
        var sorted = rows.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var content = string.Join("\n", sorted);
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, sorted.LongLength, hash);
    }
}
