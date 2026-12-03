using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryTransitionTests
{
    private const string sourceProfile = "brew-measurement-v1";
    private const string targetProfile = "inventory-history-v1";
    private const string sourceHash =
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a";
    private const string targetHash =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string archivedPredecessorHash =
        "d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4";
    private const string candidateOperationDigest =
        "803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279";
    private const string candidateTransactionDigest =
        "6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1";
    private const string emptyTableDigest =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static readonly string[] addedTables = ["inventory_transaction"];

    [Fact]
    public void Closed_inventory_history_definition_pins_profiles_hashes_table_counts_command_count_and_exact_grant_set()
    {
        var transition = BrewPlanFixtureTransitionDefinition.InventoryHistory;
        Assert.Equal(sourceProfile, transition.BaselineProfileId);
        Assert.Equal(targetProfile, transition.CandidateProfileId);
        Assert.Equal(sourceHash, transition.BaselineHash);
        Assert.Equal(targetHash, transition.CandidateHash);
        Assert.Equal(12, transition.CommandCount);
        Assert.Equal(29, transition.BaselineTableCount);
        Assert.Equal(30, transition.CandidateTableCount);
        Assert.Equal(addedTables, transition.AdditionalTableNames);
        Assert.Empty(typeof(BrewPlanFixtureTransitionDefinition).GetConstructors());
    }

    [Fact]
    public void Prior_transition_definitions_remain_unchanged()
    {
        var legacy = BrewPlanFixtureTransitionDefinition.Legacy;
        var resources = BrewPlanFixtureTransitionDefinition.Resources;
        var sessionDetail = BrewPlanFixtureTransitionDefinition.SessionDetail;
        var measurement = BrewPlanFixtureTransitionDefinition.Measurement;

        Assert.Equal("baseline-v1", legacy.BaselineProfileId);
        Assert.Equal("brew-plan-v1", legacy.CandidateProfileId);
        Assert.Equal(48, legacy.CommandCount);
        Assert.Equal(16, legacy.BaselineTableCount);
        Assert.Equal(18, legacy.CandidateTableCount);
        Assert.Equal(new[] { "brew_plan_step", "brew_session" }, legacy.AdditionalTableNames);

        Assert.Equal("brew-plan-v1", resources.BaselineProfileId);
        Assert.Equal("brew-plan-resources-v1", resources.CandidateProfileId);
        Assert.Equal(28, resources.CommandCount);
        Assert.Equal(18, resources.BaselineTableCount);
        Assert.Equal(22, resources.CandidateTableCount);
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

        Assert.Equal("brew-plan-resources-v1", sessionDetail.BaselineProfileId);
        Assert.Equal("brew-session-detail-v1", sessionDetail.CandidateProfileId);
        Assert.Equal(24, sessionDetail.CommandCount);
        Assert.Equal(22, sessionDetail.BaselineTableCount);
        Assert.Equal(25, sessionDetail.CandidateTableCount);
        Assert.Equal(
            new[] { "brew_ingredient_usage", "brew_session_step", "brew_usage_revision" },
            sessionDetail.AdditionalTableNames
        );

        Assert.Equal("brew-session-detail-v1", measurement.BaselineProfileId);
        Assert.Equal(sourceProfile, measurement.CandidateProfileId);
        Assert.Equal(sourceHash, measurement.CandidateHash);
        Assert.Equal(51, measurement.CommandCount);
        Assert.Equal(25, measurement.BaselineTableCount);
        Assert.Equal(29, measurement.CandidateTableCount);
        Assert.Equal(
            new[]
            {
                "brew_measurement",
                "brew_measurement_selection",
                "measurement_correction",
                "measurement_revision",
            },
            measurement.AdditionalTableNames
        );
    }

    [Fact]
    public void Exact_measurement_identity_and_manifests_are_accepted_and_archive_is_preserved()
    {
        var transition = BrewPlanFixtureTransitionDefinition.InventoryHistory;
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
            "brew-measurement-fixtures.pre-inventory-history.manifest.json"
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
    public void Current_measurement_identity_mismatch_is_refused(string defect)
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
                BrewPlanFixtureTransitionDefinition.InventoryHistory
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
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    [InlineData("brew-plan-resources-v1")]
    [InlineData("brew-session-detail-v1")]
    [InlineData("inventory-history-v1")]
    public void Only_measurement_profile_can_start_the_inventory_history_transition(string profile)
    {
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                Settings(profile),
                Entry(),
                Ownership(),
                schemaHash,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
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
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Fact]
    public void Lock_time_baseline_uses_unchanged_29_measurement_tuples_and_empty_inventory_transaction()
    {
        DomainOperationRow[] predecessorOperations =
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
        ];
        var encodedOperations = predecessorOperations
            .Select(EncodeFull22FieldOperation)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var independentSourceOpDigest = Convert
            .ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', encodedOperations)))
            )
            .ToLowerInvariant();

        Assert.Equal(22, predecessorOperations.Length);
        Assert.Equal(emptyTableDigest, HashEmpty());

        var baselineTables = IndependentBaselineTables(independentSourceOpDigest);
        Assert.Equal(30, baselineTables.Count);
        Assert.Equal(
            new ReadTableManifest("domain_operation", 22, independentSourceOpDigest),
            Source().Tables.Single(table => table.TableName == "domain_operation")
        );
        var transactionEntry = Assert.Single(
            baselineTables,
            item => item.TableName == "inventory_transaction"
        );
        Assert.Equal(0, transactionEntry.RowCount);
        Assert.Equal(emptyTableDigest, transactionEntry.ContentSha256);

        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                baselineTables,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
        Assert.Equal(
            BrewPlanFixtureDataState.Baseline,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                baselineTables.Reverse().ToArray(),
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Fact]
    public void Complete_live_candidate_is_recognized_independent_of_table_order()
    {
        var actual = Target().Tables.Reverse().ToArray();
        Assert.Equal(30, actual.Length);
        Assert.Equal(
            new ReadTableManifest("domain_operation", 28, candidateOperationDigest),
            actual.Single(row => row.TableName == "domain_operation")
        );
        Assert.Equal(
            new ReadTableManifest("inventory_transaction", 6, candidateTransactionDigest),
            actual.Single(row => row.TableName == "inventory_transaction")
        );
        Assert.Equal(
            BrewPlanFixtureDataState.Candidate,
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData("error-code")]
    [InlineData("confirmed-preview-hash")]
    [InlineData("candidate-usage-revision-id")]
    [InlineData("confirmation-callback-digest")]
    public void Drift_in_full_operation_fields_is_rejected(string fieldDefect)
    {
        DomainOperationRow[] driftedOperations =
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
        ];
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
                    "00000040-0000-0000-0000-000000000099"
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
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData("row-count")]
    [InlineData("content-digest")]
    public void Candidate_transaction_row_count_or_digest_drift_is_rejected(string defect)
    {
        var actual = Target().Tables.ToList();
        var txIndex = actual.FindIndex(row => row.TableName == "inventory_transaction");
        actual[txIndex] = defect switch
        {
            "row-count" => actual[txIndex] with { RowCount = 5 },
            "content-digest" => actual[txIndex] with { ContentSha256 = new string('f', 64) },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData(1, emptyTableDigest)]
    [InlineData(0, "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff")]
    public void Nonempty_inventory_transaction_cannot_be_treated_as_a_baseline(
        int rowCount,
        string digest
    )
    {
        var sourceOp = Source().Tables.Single(row => row.TableName == "domain_operation");
        var actual = IndependentBaselineTables(sourceOp.ContentSha256)
            .Select(row =>
                row.TableName == "inventory_transaction"
                    ? new ReadTableManifest("inventory_transaction", rowCount, digest)
                    : row
            )
            .ToArray();
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("duplicate")]
    [InlineData("old-fact")]
    [InlineData("partial-candidate-transaction")]
    [InlineData("partial-candidate-operations")]
    public void Mixed_incomplete_or_foreign_live_tables_are_refused(string defect)
    {
        var sourceOp = Source().Tables.Single(row => row.TableName == "domain_operation");
        var actual = IndependentBaselineTables(sourceOp.ContentSha256).ToList();
        switch (defect)
        {
            case "missing":
                actual.RemoveAt(0);
                break;
            case "extra":
                actual.Add(
                    new ReadTableManifest("unreviewed_inventory_history_table", 0, HashEmpty())
                );
                break;
            case "duplicate":
                actual[1] = actual[0];
                break;
            case "old-fact":
                actual[0] = actual[0] with { ContentSha256 = new string('0', 64) };
                break;
            case "partial-candidate-transaction":
                ReplaceWithTargetTable(actual, "inventory_transaction");
                break;
            case "partial-candidate-operations":
                ReplaceWithTargetTable(actual, "domain_operation");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Fact]
    public void Candidate_missing_inventory_operation_rows_with_transactions_present_is_refused()
    {
        var sourceOp = Source().Tables.Single(row => row.TableName == "domain_operation");
        var actual = Target().Tables.ToList();
        var opIndex = actual.FindIndex(row => row.TableName == "domain_operation");
        actual[opIndex] = sourceOp;

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                actual,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Fact]
    public void Exactly_twelve_single_row_results_are_accepted()
    {
        Assert.Null(
            Record.Exception(() =>
                BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                    Enumerable.Repeat(1, 12),
                    BrewPlanFixtureTransitionDefinition.InventoryHistory
                )
            )
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(24)]
    [InlineData(51)]
    public void Wrong_command_counts_are_not_accepted_for_inventory_history(int count) =>
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                Enumerable.Repeat(1, count),
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 2)]
    [InlineData(5, 0)]
    [InlineData(6, -1)]
    [InlineData(6, 2)]
    [InlineData(11, 0)]
    [InlineData(11, -1)]
    [InlineData(11, 2)]
    public void Every_command_must_affect_exactly_one_row(int index, int affected)
    {
        var rows = Enumerable.Repeat(1, 12).ToArray();
        rows[index] = affected;

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                rows,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Fact]
    public void Aggregate_sum_of_twelve_with_individual_failures_is_rejected()
    {
        var rows = Enumerable.Repeat(1, 12).ToArray();
        rows[0] = 2;
        rows[11] = 0;

        Assert.Equal(12, rows.Sum());
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateAffectedRows(
                rows,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        );
    }

    [Theory]
    [InlineData("inventory_transaction", false, false, false)]
    [InlineData("inventory_transaction", true, true, true)]
    public void Exact_baseline_and_candidate_acls_are_accepted_for_inventory_transaction(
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
    [InlineData("inventory_transaction", false, true, true, false)]
    [InlineData("inventory_transaction", false, false, true, false)]
    [InlineData("inventory_transaction", true, false, true, false)]
    [InlineData("inventory_transaction", true, false, false, false)]
    [InlineData("inventory_transaction", false, false, false, true)]
    [InlineData("inventory_transaction", true, true, true, true)]
    public void Inventory_transaction_acls_reject_column_only_wrong_state_and_non_select_or_grant_option_privileges(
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

    private static void ReplaceWithTargetTable(List<ReadTableManifest> tables, string tableName) =>
        tables[tables.FindIndex(row => row.TableName == tableName)] = Target()
            .Tables.Single(row => row.TableName == tableName);

    private static IReadOnlyList<ReadTableManifest> IndependentBaselineTables(
        string operationDigest
    ) =>
        Source()
            .Tables.Where(row => row.TableName != "domain_operation")
            .Append(new ReadTableManifest("domain_operation", 22, operationDigest))
            .Concat(addedTables.Select(name => new ReadTableManifest(name, 0, HashEmpty())))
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
