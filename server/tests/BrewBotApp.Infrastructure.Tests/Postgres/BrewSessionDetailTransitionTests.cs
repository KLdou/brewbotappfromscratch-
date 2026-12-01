using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailTransitionTests
{
    private const string sourceProfile = "brew-plan-resources-v1";
    private const string targetProfile = "brew-session-detail-v1";
    private const string sourceHash =
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367";
    private const string targetHash =
        "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string archivedPredecessorHash =
        "677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e";
    private const string fullFormatBaselineOperationDigest =
        "8d734e6266ed1839b85181c4f7906bdcb745608eee8d1002256573d208782d1f";
    private const string legacy10FieldOperationDigest =
        "deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11";

    [Fact]
    public void Closed_session_detail_definition_pins_profiles_hashes_command_count_and_exact_grant_set()
    {
        var transition = BrewPlanFixtureTransitionDefinition.SessionDetail;
        Assert.Equal(sourceProfile, transition.BaselineProfileId);
        Assert.Equal(targetProfile, transition.CandidateProfileId);
        Assert.Equal(sourceHash, transition.BaselineHash);
        Assert.Equal(targetHash, transition.CandidateHash);
        Assert.Equal(24, transition.CommandCount);
        Assert.Equal(
            new[] { "brew_ingredient_usage", "brew_session_step", "brew_usage_revision" },
            transition.AdditionalTableNames
        );
        Assert.Empty(typeof(BrewPlanFixtureTransitionDefinition).GetConstructors());
    }

    [Fact]
    public void Prior_transition_definitions_remain_unchanged()
    {
        var legacy = BrewPlanFixtureTransitionDefinition.Legacy;
        var resources = BrewPlanFixtureTransitionDefinition.Resources;

        Assert.Equal("baseline-v1", legacy.BaselineProfileId);
        Assert.Equal("brew-plan-v1", legacy.CandidateProfileId);
        Assert.Equal(48, legacy.CommandCount);
        Assert.Equal(new[] { "brew_plan_step", "brew_session" }, legacy.AdditionalTableNames);

        Assert.Equal("brew-plan-v1", resources.BaselineProfileId);
        Assert.Equal(sourceProfile, resources.CandidateProfileId);
        Assert.Equal(sourceHash, resources.CandidateHash);
        Assert.Equal(28, resources.CommandCount);
        Assert.Equal(
            new[]
            {
                "brew_plan_equipment",
                "brew_plan_water",
                "brew_plan_water_addition",
                "water_profile",
            },
            resources.AdditionalTableNames
        );
    }

    [Fact]
    public void Exact_resources_identity_and_manifests_are_accepted_and_archive_is_preserved()
    {
        var transition = BrewPlanFixtureTransitionDefinition.SessionDetail;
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
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateManifests(Source(), Target(), transition)
            )
        );

        var archivePath = Path.Combine(
            Root(),
            "server",
            "tests",
            "BrewBotApp.TestSupport",
            "Fixtures",
            "Reads",
            "brew-plan-resources-fixtures.pre-session-detail.manifest.json"
        );
        Assert.Equal(
            archivedPredecessorHash,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(archivePath))).ToLowerInvariant()
        );
    }

    [Theory]
    [InlineData("database")]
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
    public void Current_resources_identity_mismatch_is_refused(string defect)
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
            "malformed-nonce" => entry with { OwnershipNonce = "short" },
            "schema" => entry with { SchemaSha256 = new string('0', 64) },
            "fixture" => entry with { FixtureSha256 = targetHash },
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
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("database-marker")]
    [InlineData("role-marker")]
    [InlineData("live-schema")]
    public void Live_ownership_and_schema_mismatches_are_refused(string defect)
    {
        var entry = Entry();
        var validMarker = $"BrewBotAppRead:v1:{entry.Generation}:{entry.OwnershipNonce}";
        var ownership = new EquipmentFixtureOwnershipSnapshot(
            entry.DatabaseName,
            defect == "database-oid" ? 999u : entry.DatabaseOid,
            entry.ReaderRoleName,
            defect == "role-oid" ? 999u : entry.ReaderRoleOid,
            defect == "server" ? "foreign-server" : entry.ServerIdentity,
            defect == "database-marker" ? null : validMarker,
            defect == "role-marker" ? "foreign-marker" : validMarker
        );
        var liveSchema = defect == "live-schema" ? new string('0', 64) : schemaHash;

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                Settings(),
                entry,
                ownership,
                liveSchema,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    [InlineData("brew-session-detail-v1")]
    public void Only_resources_profile_can_start_the_session_detail_transition(string profile)
    {
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                Settings(profile),
                Entry(),
                Ownership(),
                schemaHash,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData(false, "fixture")]
    [InlineData(false, "source")]
    [InlineData(false, "schema")]
    [InlineData(false, "migrations")]
    [InlineData(false, "tables")]
    [InlineData(true, "fixture")]
    [InlineData(true, "source")]
    [InlineData(true, "schema")]
    [InlineData(true, "migrations")]
    [InlineData(true, "tables")]
    public void Manifest_or_source_drift_is_rejected(bool targetSide, string defect)
    {
        var source = Source();
        var candidate = Target();
        var manifest = targetSide ? candidate : source;
        manifest = defect switch
        {
            "fixture" => manifest with { FixtureSha256 = new string('0', 64) },
            "source" => manifest with { FixtureSourceSha256 = new string('0', 64) },
            "schema" => manifest with { SchemaSha256 = new string('0', 64) },
            "migrations" => manifest with { Migrations = ["not-the-migration"] },
            "tables" => manifest with { Tables = manifest.Tables.Skip(1).ToArray() },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateManifests(
                targetSide ? source : manifest,
                targetSide ? manifest : candidate,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Fact]
    public void Lock_time_baseline_uses_independent_22_field_operation_digest_and_three_empty_tables()
    {
        var predecessorOperations = ReadFixtureData.CreateOperations();
        var encodedOperations = predecessorOperations
            .Select(EncodeFull22FieldOperation)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var independentOpDigest = Convert
            .ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', encodedOperations)))
            )
            .ToLowerInvariant();

        Assert.Equal(2, predecessorOperations.Count);
        Assert.Equal(fullFormatBaselineOperationDigest, independentOpDigest);
        Assert.NotEqual(legacy10FieldOperationDigest, independentOpDigest);

        var baselineTables = IndependentBaselineTables(independentOpDigest);
        Assert.Equal(25, baselineTables.Count);
        Assert.Equal(
            legacy10FieldOperationDigest,
            Source().Tables.Single(table => table.TableName == "domain_operation").ContentSha256
        );
        foreach (
            var table in new[]
            {
                "brew_ingredient_usage",
                "brew_session_step",
                "brew_usage_revision",
            }
        )
        {
            var entry = Assert.Single(baselineTables, item => item.TableName == table);
            Assert.Equal(0, entry.RowCount);
            Assert.Equal(HashEmpty(), entry.ContentSha256);
        }

        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                baselineTables,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                baselineTables.Reverse().ToArray(),
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Fact]
    public void Complete_live_candidate_is_recognized_independent_of_table_order()
    {
        var actual = Target().Tables.Reverse().ToArray();
        Assert.Equal(25, actual.Length);
        Assert.Equal(8, actual.Single(row => row.TableName == "domain_operation").RowCount);
        Assert.Equal(3, actual.Single(row => row.TableName == "brew_session_step").RowCount);
        Assert.Equal(5, actual.Single(row => row.TableName == "brew_ingredient_usage").RowCount);
        Assert.Equal(6, actual.Single(row => row.TableName == "brew_usage_revision").RowCount);
        Assert.Equal(
            BrewPlanFixtureDataState.Candidate,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("error-code")]
    [InlineData("confirmed-preview-hash")]
    [InlineData("candidate-usage-revision-id")]
    [InlineData("confirmation-callback-digest")]
    public void Old_10_field_digest_and_drift_in_formerly_unobserved_operation_fields_are_rejected(
        string fieldDefect
    )
    {
        var oldProjectionBaseline = Source()
            .Tables.Concat(
                new[]
                {
                    "brew_ingredient_usage",
                    "brew_session_step",
                    "brew_usage_revision",
                }.Select(name => new ReadTableManifest(name, 0, HashEmpty()))
            )
            .ToArray();
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                oldProjectionBaseline,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );

        var driftedOperations = ReadFixtureData.CreateOperations().ToArray();
        switch (fieldDefect)
        {
            case "error-code":
                driftedOperations[0].ErrorCode = "UNEXPECTED_DRIFT";
                break;
            case "confirmed-preview-hash":
                driftedOperations[0].ConfirmedPreviewHash = new string('f', 64);
                break;
            case "candidate-usage-revision-id":
                driftedOperations[1].CandidateUsageRevisionId = Guid.Parse(
                    "00000030-0000-0000-0000-000000000099"
                );
                break;
            case "confirmation-callback-digest":
                driftedOperations[1].ConfirmationCallbackDigest = [0x01, 0x02];
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(fieldDefect));
        }

        var driftedOpDigest = Convert
            .ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(
                        string.Join(
                            '\n',
                            driftedOperations
                                .Select(EncodeFull22FieldOperation)
                                .Order(StringComparer.Ordinal)
                        )
                    )
                )
            )
            .ToLowerInvariant();

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                IndependentBaselineTables(driftedOpDigest),
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("brew_ingredient_usage")]
    [InlineData("brew_session_step")]
    [InlineData("brew_usage_revision")]
    public void Nonempty_new_table_cannot_be_treated_as_a_baseline(string table)
    {
        var actual = IndependentBaselineTables(fullFormatBaselineOperationDigest)
            .Select(row => row.TableName == table ? row with { RowCount = 1 } : row)
            .ToArray();
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("old-fact")]
    [InlineData("partial-candidate-step")]
    [InlineData("partial-candidate-operations")]
    public void Mixed_incomplete_or_foreign_live_tables_are_refused(string defect)
    {
        var actual = IndependentBaselineTables(fullFormatBaselineOperationDigest).ToList();
        switch (defect)
        {
            case "missing":
                actual.RemoveAt(0);
                break;
            case "extra":
                actual.Add(new ReadTableManifest("unreviewed_session_table", 0, HashEmpty()));
                break;
            case "duplicate":
                actual[1] = actual[0];
                break;
            case "old-fact":
                actual[0] = actual[0] with { ContentSha256 = new string('0', 64) };
                break;
            case "partial-candidate-step":
                actual[actual.FindIndex(row => row.TableName == "brew_session_step")] = Target()
                    .Tables.Single(row => row.TableName == "brew_session_step");
                break;
            case "partial-candidate-operations":
                actual[actual.FindIndex(row => row.TableName == "domain_operation")] = Target()
                    .Tables.Single(row => row.TableName == "domain_operation");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Fact]
    public void Candidate_missing_full_operation_rows_with_new_tables_present_is_refused()
    {
        var actual = Target().Tables.ToList();
        var opIndex = actual.FindIndex(row => row.TableName == "domain_operation");
        actual[opIndex] = new ReadTableManifest(
            "domain_operation",
            2,
            fullFormatBaselineOperationDigest
        );

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Fact]
    public void Exactly_twenty_four_single_row_results_are_accepted()
    {
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                    Enumerable.Repeat(1, 24),
                    BrewPlanFixtureTransitionDefinition.SessionDetail
                )
            )
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(23)]
    [InlineData(25)]
    [InlineData(28)]
    [InlineData(48)]
    public void Wrong_command_counts_are_not_accepted_for_session_detail(int count) =>
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                Enumerable.Repeat(1, count),
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    public void Every_command_must_affect_exactly_one_row(int affected)
    {
        var rows = Enumerable.Repeat(1, 24).ToArray();
        rows[20] = affected;

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                rows,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Fact]
    public void Aggregate_sum_of_twenty_four_with_individual_failures_is_rejected()
    {
        var rows = Enumerable.Repeat(1, 24).ToArray();
        rows[0] = 2;
        rows[23] = 0;

        Assert.Equal(24, rows.Sum());
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                rows,
                BrewPlanFixtureTransitionDefinition.SessionDetail
            )
        );
    }

    [Theory]
    [InlineData("brew_ingredient_usage", false, false, false)]
    [InlineData("brew_ingredient_usage", true, true, true)]
    [InlineData("brew_session_step", false, false, false)]
    [InlineData("brew_session_step", true, true, true)]
    [InlineData("brew_usage_revision", false, false, false)]
    [InlineData("brew_usage_revision", true, true, true)]
    public void Exact_baseline_and_candidate_acls_are_accepted_for_all_three_added_tables(
        string table,
        bool expectSelect,
        bool tableSelect,
        bool anyColumnSelect
    )
    {
        BrewPlanReadFixtureUpdater.ValidateResourceGrantInspection(
            table,
            expectSelect,
            tableSelect,
            anyColumnSelect,
            hasNonSelectPrivilege: false
        );
    }

    [Theory]
    [InlineData("brew_ingredient_usage", false, true, true, false)]
    [InlineData("brew_ingredient_usage", false, false, true, false)]
    [InlineData("brew_ingredient_usage", true, false, true, false)]
    [InlineData("brew_ingredient_usage", true, false, false, false)]
    [InlineData("brew_ingredient_usage", false, false, false, true)]
    [InlineData("brew_ingredient_usage", true, true, true, true)]
    [InlineData("brew_session_step", false, true, true, false)]
    [InlineData("brew_session_step", false, false, true, false)]
    [InlineData("brew_session_step", true, false, true, false)]
    [InlineData("brew_session_step", true, false, false, false)]
    [InlineData("brew_session_step", false, false, false, true)]
    [InlineData("brew_session_step", true, true, true, true)]
    [InlineData("brew_usage_revision", false, true, true, false)]
    [InlineData("brew_usage_revision", false, false, true, false)]
    [InlineData("brew_usage_revision", true, false, true, false)]
    [InlineData("brew_usage_revision", true, false, false, false)]
    [InlineData("brew_usage_revision", false, false, false, true)]
    [InlineData("brew_usage_revision", true, true, true, true)]
    public void Added_table_acls_reject_column_only_wrong_state_and_non_select_or_grant_option_privileges(
        string table,
        bool expectSelect,
        bool tableSelect,
        bool anyColumnSelect,
        bool hasNonSelectPrivilege
    )
    {
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanReadFixtureUpdater.ValidateResourceGrantInspection(
                table,
                expectSelect,
                tableSelect,
                anyColumnSelect,
                hasNonSelectPrivilege
            )
        );
    }

    private static IReadOnlyList<ReadTableManifest> IndependentBaselineTables(
        string operationDigest
    ) =>
        Source()
            .Tables.Where(row => row.TableName != "domain_operation")
            .Append(new ReadTableManifest("domain_operation", 2, operationDigest))
            .Concat(
                new[]
                {
                    "brew_ingredient_usage",
                    "brew_session_step",
                    "brew_usage_revision",
                }.Select(name => new ReadTableManifest(name, 0, HashEmpty()))
            )
            .OrderBy(row => row.TableName, StringComparer.Ordinal)
            .ToArray();

    private static string EncodeFull22FieldOperation(DomainOperationRow row) =>
        DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.Kind,
            row.IdempotencyKey,
            row.RequestHash,
            row.Status,
            row.SourceMessageId,
            row.TargetPlanId,
            row.TargetSessionId,
            row.CandidateRecipeVersionId,
            row.CandidateMeasurementRevisionId,
            row.CandidateUsageRevisionId,
            row.ExpiresAt,
            row.CommittedAt,
            row.ConfirmedPreviewHash,
            row.ConfirmedAt,
            row.ConfirmationSourceMessageId,
            row.ConfirmationCallbackDigest is null
                ? null
                : Convert.ToHexString(row.ConfirmationCallbackDigest).ToLowerInvariant(),
            row.ErrorCode,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );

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

    private static string Root()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root is unavailable.");
    }
}
