using System.Security.Cryptography;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesTransitionTests
{
    private const string sourceProfile = "brew-plan-v1";
    private const string targetProfile = "brew-plan-resources-v1";
    private const string sourceHash =
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189";
    private const string targetHash =
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";

    [Fact]
    public void Closed_resource_definition_pins_profiles_hashes_command_count_and_exact_grant_set()
    {
        var transition = BrewPlanFixtureTransitionDefinition.Resources;
        Assert.Equal(sourceProfile, transition.BaselineProfileId);
        Assert.Equal(targetProfile, transition.CandidateProfileId);
        Assert.Equal(sourceHash, transition.BaselineHash);
        Assert.Equal(targetHash, transition.CandidateHash);
        Assert.Equal(28, transition.CommandCount);
        Assert.Equal(
            new[]
            {
                "brew_plan_equipment",
                "brew_plan_water",
                "brew_plan_water_addition",
                "water_profile",
            },
            transition.AdditionalTableNames
        );
        Assert.Empty(typeof(BrewPlanFixtureTransitionDefinition).GetConstructors());
    }

    [Fact]
    public void Legacy_definition_preserves_the_existing_default_transition()
    {
        var transition = BrewPlanFixtureTransitionDefinition.Legacy;
        Assert.Equal("baseline-v1", transition.BaselineProfileId);
        Assert.Equal(sourceProfile, transition.CandidateProfileId);
        Assert.Equal(
            "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8",
            transition.BaselineHash
        );
        Assert.Equal(sourceHash, transition.CandidateHash);
        Assert.Equal(48, transition.CommandCount);
        Assert.Equal(new[] { "brew_plan_step", "brew_session" }, transition.AdditionalTableNames);
    }

    [Fact]
    public void Exact_current_plan_identity_is_accepted()
    {
        var transition = BrewPlanFixtureTransitionDefinition.Resources;
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateBaseline(
                    Settings(),
                    Entry(),
                    Ownership(),
                    schemaHash,
                    transition
                )
            )
        );
    }

    [Fact]
    public void Exact_current_plan_and_resource_manifests_are_accepted()
    {
        var transition = BrewPlanFixtureTransitionDefinition.Resources;
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateManifests(Source(), Target(), transition)
            )
        );
    }

    [Theory]
    [InlineData("database")]
    [InlineData("role")]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("nonce")]
    [InlineData("schema")]
    [InlineData("fixture")]
    [InlineData("stage")]
    [InlineData("cleaned")]
    public void Current_plan_identity_mismatch_is_refused(string defect)
    {
        var entry = Entry();
        entry = defect switch
        {
            "database" => entry with { DatabaseName = "brewbotapp" },
            "role" => entry with { ReaderRoleName = "postgres" },
            "database-oid" => entry with { DatabaseOid = 999 },
            "role-oid" => entry with { ReaderRoleOid = 999 },
            "server" => entry with { ServerIdentity = "foreign" },
            "nonce" => entry with { OwnershipNonce = new string('b', 48) },
            "schema" => entry with { SchemaSha256 = new string('0', 64) },
            "fixture" => entry with { FixtureSha256 = Target().FixtureSha256 },
            "stage" => entry with { Stage = "Failed" },
            "cleaned" => entry with
            {
                CleanedUpAtUtc = DateTimeOffset.Parse("2026-10-15T00:00:00Z"),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                Settings(),
                entry,
                Ownership(),
                schemaHash,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-resources-v1")]
    public void Only_current_plan_profile_can_start_the_resource_transition(string profile)
    {
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                Settings(profile),
                Entry(),
                Ownership(),
                schemaHash,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Fact]
    public void Complete_live_baseline_includes_four_independently_empty_extra_tables()
    {
        var actual = BaselineTables();
        Assert.Equal(22, actual.Count);
        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Fact]
    public void Complete_live_candidate_is_recognized_independent_of_table_order()
    {
        var actual = Target().Tables.Reverse().ToArray();
        Assert.Equal(22, actual.Length);
        Assert.Equal(21, actual.Single(row => row.TableName == "brew_plan_ingredient").RowCount);
        Assert.Equal(
            BrewPlanFixtureDataState.Candidate,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Theory]
    [InlineData("brew_plan_equipment")]
    [InlineData("brew_plan_water")]
    [InlineData("brew_plan_water_addition")]
    [InlineData("water_profile")]
    public void Unknown_nonempty_extra_table_cannot_be_treated_as_a_baseline(string table)
    {
        var actual = BaselineTables()
            .Select(row => row.TableName == table ? row with { RowCount = 1 } : row)
            .ToArray();
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("old-fact")]
    [InlineData("partial-candidate")]
    public void Mixed_incomplete_or_foreign_live_tables_are_refused(string defect)
    {
        var actual = BaselineTables().ToList();
        switch (defect)
        {
            case "missing":
                actual.RemoveAt(0);
                break;
            case "extra":
                actual.Add(new ReadTableManifest("unreviewed_resource", 0, HashEmpty()));
                break;
            case "duplicate":
                actual[1] = actual[0];
                break;
            case "old-fact":
                actual[0] = actual[0] with { ContentSha256 = new string('0', 64) };
                break;
            case "partial-candidate":
                actual[actual.FindIndex(row => row.TableName == "brew_plan_equipment")] = Target()
                    .Tables.Single(row => row.TableName == "brew_plan_equipment");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Fact]
    public void Exactly_twenty_eight_single_row_results_are_accepted()
    {
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                    Enumerable.Repeat(1, 28),
                    BrewPlanFixtureTransitionDefinition.Resources
                )
            )
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(27)]
    [InlineData(29)]
    [InlineData(48)]
    public void Legacy_or_incomplete_command_counts_are_not_accepted_for_resources(int count) =>
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                Enumerable.Repeat(1, count),
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    public void Every_insert_must_affect_exactly_one_row(int affected)
    {
        var rows = Enumerable.Repeat(1, 28).ToArray();
        BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
            rows,
            BrewPlanFixtureTransitionDefinition.Resources
        );
        rows[13] = affected;
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                rows,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Theory]
    [InlineData(false, "fixture")]
    [InlineData(false, "source")]
    [InlineData(false, "tables")]
    [InlineData(true, "fixture")]
    [InlineData(true, "source")]
    [InlineData(true, "schema")]
    [InlineData(true, "tables")]
    public void Manifest_or_source_drift_is_rejected(bool target, string defect)
    {
        var source = Source();
        var candidate = Target();
        var manifest = target ? candidate : source;
        manifest = defect switch
        {
            "fixture" => manifest with { FixtureSha256 = new string('0', 64) },
            "source" => manifest with { FixtureSourceSha256 = new string('0', 64) },
            "schema" => manifest with { SchemaSha256 = new string('0', 64) },
            "tables" => manifest with { Tables = manifest.Tables.Skip(1).ToArray() },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateManifests(
                target ? source : manifest,
                target ? manifest : candidate,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    private static IReadOnlyList<ReadTableManifest> BaselineTables() =>
        Source()
            .Tables.Concat(
                new[]
                {
                    "brew_plan_equipment",
                    "brew_plan_water",
                    "brew_plan_water_addition",
                    "water_profile",
                }.Select(name => new ReadTableManifest(name, 0, HashEmpty()))
            )
            .OrderBy(row => row.TableName, StringComparer.Ordinal)
            .ToArray();

    private static string HashEmpty() =>
        Convert.ToHexString(SHA256.HashData([])).ToLowerInvariant();

    private static ReadDatabaseManifest Source() =>
        ReadFixtureProfiles.Resolve(sourceProfile).LoadExpectedManifest();

    private static ReadDatabaseManifest Target() =>
        ReadFixtureProfiles.Resolve(targetProfile).LoadExpectedManifest();

    private static ReadDatabaseRegistryEntry Entry() =>
        BrewPlanFixtureMaintenanceGuardTests.Entry() with
        {
            FixtureSha256 = sourceHash,
        };

    private static ReadTestDatabaseSettings Settings(string profile = sourceProfile) =>
        ReadTestDatabaseSettings.Create(
            BrewPlanFixtureMaintenanceGuardTests.Connection(),
            BrewPlanFixtureMaintenanceGuardTests.Generation,
            101,
            202,
            "synthetic-server",
            new string('a', 48),
            fixtureProfileId: profile
        );

    private static EquipmentFixtureOwnershipSnapshot Ownership() =>
        new(
            "bbget_" + BrewPlanFixtureMaintenanceGuardTests.Generation,
            101,
            "bbgetr_" + BrewPlanFixtureMaintenanceGuardTests.Generation,
            202,
            "synthetic-server",
            "BrewBotAppRead:v1:"
                + BrewPlanFixtureMaintenanceGuardTests.Generation
                + ":"
                + new string('a', 48),
            "BrewBotAppRead:v1:"
                + BrewPlanFixtureMaintenanceGuardTests.Generation
                + ":"
                + new string('a', 48)
        );
}
