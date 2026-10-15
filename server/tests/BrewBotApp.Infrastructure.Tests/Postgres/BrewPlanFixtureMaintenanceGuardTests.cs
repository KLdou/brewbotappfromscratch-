using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureMaintenanceGuardTests
{
    internal const string Generation = "3569b40545ab702eed6149f26a7fb217";
    internal const string BaselineHash =
        "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8";
    internal const string CandidateHash =
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string nonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void Exact_baseline_identity_and_manifests_are_accepted()
    {
        BrewPlanFixtureUpdateGuard.ValidateBaseline(Settings(), Entry(), Ownership(), schemaHash);
        BrewPlanFixtureUpdateGuard.ValidateManifests(
            ReadDatabaseManifest.LoadDefault(),
            Candidate()
        );
    }

    [Theory]
    [InlineData("database")]
    [InlineData("generation")]
    [InlineData("role")]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("nonce")]
    [InlineData("malformed-nonce")]
    [InlineData("schema")]
    [InlineData("fixture")]
    [InlineData("stage")]
    [InlineData("cleaned")]
    public void Any_baseline_metadata_mismatch_is_rejected(string defect)
    {
        var entry = Entry();
        entry = defect switch
        {
            "database" => entry with { DatabaseName = "brewbotapp" },
            "generation" => entry with { Generation = new string('b', 32) },
            "role" => entry with { ReaderRoleName = "postgres" },
            "database-oid" => entry with { DatabaseOid = 999 },
            "role-oid" => entry with { ReaderRoleOid = 999 },
            "server" => entry with { ServerIdentity = "different" },
            "nonce" => entry with { OwnershipNonce = new string('b', 48) },
            "malformed-nonce" => entry with { OwnershipNonce = "short" },
            "schema" => entry with { SchemaSha256 = new string('0', 64) },
            "fixture" => entry with { FixtureSha256 = CandidateHash },
            "stage" => entry with { Stage = "Failed" },
            "cleaned" => entry with
            {
                CleanedUpAtUtc = DateTimeOffset.Parse("2026-10-14T00:00:00Z"),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(Settings(), entry, Ownership(), schemaHash)
        );
    }

    [Theory]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("database-marker")]
    [InlineData("role-marker")]
    [InlineData("schema")]
    [InlineData("missing-oids")]
    [InlineData("zero-oids")]
    [InlineData("candidate-profile")]
    public void Independent_live_and_configured_identity_cannot_be_bypassed(string defect)
    {
        var live = Ownership();
        live = defect switch
        {
            "database-oid" => live with { DatabaseOid = 999 },
            "role-oid" => live with { ReaderRoleOid = 999 },
            "server" => live with { ServerIdentity = "different" },
            "database-marker" => live with { DatabaseMarker = null },
            "role-marker" => live with { ReaderRoleMarker = "foreign" },
            _ => live,
        };
        var settings = defect switch
        {
            "missing-oids" => ReadTestDatabaseSettings.Create(Connection(), Generation),
            "zero-oids" => ReadTestDatabaseSettings.Create(
                Connection(),
                Generation,
                0,
                0,
                "synthetic-server",
                nonce
            ),
            "candidate-profile" => ReadTestDatabaseSettings.Create(
                Connection(),
                Generation,
                101,
                202,
                "synthetic-server",
                nonce,
                ReadFixtureProfiles.BrewPlanId
            ),
            _ => Settings(),
        };
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                settings,
                Entry(),
                live,
                defect == "schema" ? new string('0', 64) : schemaHash
            )
        );
    }

    [Theory]
    [InlineData(false, "fixture")]
    [InlineData(false, "source")]
    [InlineData(false, "schema")]
    [InlineData(false, "tables")]
    [InlineData(true, "fixture")]
    [InlineData(true, "source")]
    [InlineData(true, "migration")]
    [InlineData(true, "tables")]
    public void Altered_transition_manifests_are_rejected(bool candidateSide, string defect)
    {
        var baseline = ReadDatabaseManifest.LoadDefault();
        var candidate = Candidate();
        var manifest = candidateSide ? candidate : baseline;
        manifest = defect switch
        {
            "fixture" => manifest with { FixtureSha256 = new string('0', 64) },
            "source" => manifest with { FixtureSourceSha256 = new string('0', 64) },
            "schema" => manifest with { SchemaSha256 = new string('0', 64) },
            "migration" => manifest with { Migrations = ["not-the-migration"] },
            "tables" => manifest with { Tables = manifest.Tables.Skip(1).ToArray() },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateManifests(
                candidateSide ? baseline : manifest,
                candidateSide ? manifest : candidate
            )
        );
    }

    [Fact]
    public void Full_scalar_baseline_and_candidate_are_recognized_independent_of_table_order()
    {
        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(FullBaseline().Reverse().ToArray())
        );
        Assert.Equal(
            BrewPlanFixtureDataState.Candidate,
            BrewPlanFixtureUpdateGuard.ClassifyData(Candidate().Tables.Reverse().ToArray())
        );
        Assert.NotEqual(
            ReadDatabaseManifest
                .LoadDefault()
                .Tables.Single(t => t.TableName == "brew_plan")
                .ContentSha256,
            FullBaseline().Single(t => t.TableName == "brew_plan").ContentSha256
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("mixed")]
    [InlineData("count")]
    [InlineData("hash")]
    [InlineData("partial-old-hashes")]
    public void Recovery_refuses_every_state_except_exact_full_baseline_or_candidate(string defect)
    {
        var tables = Candidate().Tables.ToList();
        switch (defect)
        {
            case "missing":
                tables.RemoveAt(0);
                break;
            case "extra":
                tables.Add(new ReadTableManifest("unrelated", 0, new string('0', 64)));
                break;
            case "duplicate":
                tables.Add(tables[0]);
                break;
            case "mixed":
                tables[tables.FindIndex(t => t.TableName == "brew_plan")] = FullBaseline()
                    .Single(t => t.TableName == "brew_plan");
                break;
            case "count":
                tables[0] = tables[0] with { RowCount = tables[0].RowCount + 1 };
                break;
            case "hash":
                tables[0] = tables[0] with { ContentSha256 = new string('0', 64) };
                break;
            case "partial-old-hashes":
                tables = ReadDatabaseManifest
                    .LoadDefault()
                    .Tables.Concat(
                        FullBaseline().Where(t => t.TableName is "brew_plan_step" or "brew_session")
                    )
                    .ToList();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(tables)
        );
    }

    [Fact]
    public void Exactly_one_row_per_each_of_48_commands_is_required()
    {
        BrewPlanFixtureUpdateGuard.ValidateAffectedRows(Enumerable.Repeat(1, 48));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("zero")]
    [InlineData("negative")]
    [InlineData("same-total")]
    public void An_equal_total_does_not_hide_missing_or_extra_rows(string defect)
    {
        var rows = Enumerable.Repeat(1, 48).ToList();
        switch (defect)
        {
            case "short":
                rows.RemoveAt(0);
                break;
            case "long":
                rows.Add(1);
                break;
            case "zero":
                rows[18] = 0;
                break;
            case "negative":
                rows[0] = -1;
                break;
            case "same-total":
                rows[18] = 0;
                rows[19] = 2;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(rows)
        );
    }

    [Theory]
    [InlineData(".")]
    [InlineData(".artifacts/brew-plan-fixtures-01")]
    [InlineData(".artifacts/brew-plan-fixtures-01/../outside")]
    [InlineData(".artifacts/brew-plan-fixtures-01-sibling/run")]
    public void Evidence_paths_outside_a_dedicated_step_directory_are_rejected(string relative)
    {
        var root = Path.GetFullPath(Directory.GetCurrentDirectory());
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
                Path.Combine(root, relative),
                root,
                false
            )
        );
    }

    internal static ReadDatabaseRegistryEntry Entry() =>
        new(
            Generation,
            "bbget_" + Generation,
            101,
            "bbgetr_" + Generation,
            202,
            "synthetic-server",
            nonce,
            "Ready",
            schemaHash,
            BaselineHash,
            DateTimeOffset.Parse("2026-10-13T09:00:00Z")
        );

    internal static string Connection() =>
        "Host=localhost;Database=bbget_"
        + Generation
        + ";Username=bbgetr_"
        + Generation
        + ";Password=synthetic-only;Pooling=false";

    private static ReadTestDatabaseSettings Settings() =>
        ReadTestDatabaseSettings.Create(
            Connection(),
            Generation,
            101,
            202,
            "synthetic-server",
            nonce
        );

    private static EquipmentFixtureOwnershipSnapshot Ownership() =>
        new(
            "bbget_" + Generation,
            101,
            "bbgetr_" + Generation,
            202,
            "synthetic-server",
            "BrewBotAppRead:v1:" + Generation + ":" + nonce,
            "BrewBotAppRead:v1:" + Generation + ":" + nonce
        );

    private static ReadDatabaseManifest Candidate() =>
        new BrewPlanReadFixtureProfile().LoadExpectedManifest();

    // Accepted baseline facts encoded with the reviewed full scalar encoder, not the old partial projection.
    private static IReadOnlyList<ReadTableManifest> FullBaseline()
    {
        var unchanged = ReadDatabaseManifest
            .LoadDefault()
            .Tables.Where(t =>
                t.TableName
                    is not "brew_plan"
                        and not "brew_plan_revision"
                        and not "brew_plan_ingredient"
            );
        return
        [
            .. unchanged,
            Table(
                "brew_plan",
                ReadFixtureData.CreateBrewPlans().Select(BrewPlanReadFixtureData.EncodeBrewPlan)
            ),
            Table(
                "brew_plan_revision",
                ReadFixtureData
                    .CreateBrewPlanRevisions()
                    .Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision)
            ),
            Table(
                "brew_plan_ingredient",
                ReadFixtureData
                    .CreateBrewPlanIngredients()
                    .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient)
            ),
            Table("brew_plan_step", []),
            Table("brew_session", []),
        ];
    }

    private static ReadTableManifest Table(string name, IEnumerable<string> rows)
    {
        var values = rows.Order(StringComparer.Ordinal).ToArray();
        return new ReadTableManifest(
            name,
            values.Length,
            Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", values))))
                .ToLowerInvariant()
        );
    }
}
