using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetSeedTests
{
    [Fact]
    public void Seed_pins_expected_migrations_and_rejects_mismatched_assembly_migrations()
    {
        var seed = new SessionAnalysisGetSeed();
        var expected = seed.GetExpectedMigrations();
        Assert.Equal(
            ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
            expected
        );

        seed.VerifyAssemblyMigrations(expected);
        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
            "20261229113734_SessionReminderSteps",
        ]);
        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
            "20261229113734_SessionReminderSteps",
            "20261230194522_TelegramReplyOutbox",
        ]);
        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
            "20261229113734_SessionReminderSteps",
            "20261230194522_TelegramReplyOutbox",
            "20261231040645_AiQuotaReservation",
        ]);
        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
            "20261229113734_SessionReminderSteps",
            "20261230194522_TelegramReplyOutbox",
            "20261231040645_AiQuotaReservation",
            "20261231085617_InventoryReceiptJournal",
        ]);
        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
            "20261229113734_SessionReminderSteps",
            "20261230194522_TelegramReplyOutbox",
            "20261231040645_AiQuotaReservation",
            "20261231085617_InventoryReceiptJournal",
            "20261231103857_TelegramReceiptOutboxLink",
        ]);
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231040645_AiQuotaReservation",
                "20261231103857_TelegramReceiptOutboxLink",
            ])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231085617_InventoryReceiptJournal",
            ])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261231040645_AiQuotaReservation",
            ])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261230194522_TelegramReplyOutbox",
            ])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations(["20261007192548_InitialFullSchema"])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261229113734_SessionReminderSteps",
            ])
        );
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261230000000_UnexpectedThird",
            ])
        );
    }

    [Fact]
    public void Seed_batch_inserts_in_fk_order_with_typed_parameters_and_two_phase_restores()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        Assert.True(batch.BatchCommands.Count > 0);

        var commands = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var sqls = commands.Select(c => c.CommandText).ToList();
        var idxDocInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.knowledge_document (", StringComparison.Ordinal)
        );
        var idxDocVerInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.knowledge_document_version (", StringComparison.Ordinal)
        );
        var idxDocRestore = sqls.FindIndex(s =>
            s.StartsWith(
                "UPDATE brew.knowledge_document SET current_version_id",
                StringComparison.Ordinal
            )
        );
        var idxRefInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.ingredient_reference (", StringComparison.Ordinal)
        );
        var idxOpInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.domain_operation (", StringComparison.Ordinal)
        );
        var idxUsageInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_ingredient_usage (", StringComparison.Ordinal)
        );
        var idxUsageRevInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_usage_revision (", StringComparison.Ordinal)
        );
        var idxUsageRestore = sqls.FindIndex(s =>
            s.StartsWith(
                "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                StringComparison.Ordinal
            )
        );
        var idxEventInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
        );

        Assert.True(idxDocInsert >= 0 && idxDocVerInsert > idxDocInsert);
        Assert.True(idxDocRestore > idxDocVerInsert);
        Assert.True(idxRefInsert > idxDocVerInsert);
        Assert.True(idxOpInsert >= 0 && idxUsageInsert > idxOpInsert);
        Assert.True(idxUsageRevInsert > idxUsageInsert && idxUsageRestore > idxUsageRevInsert);
        Assert.True(idxEventInsert > idxOpInsert);

        // Exact counts match fixture data (2 refs, 2 ops, 1 usage, 2 revs, 2 events, 1 doc, 1 docVer, 2 restores)
        Assert.Equal(
            2,
            sqls.Count(s =>
                s.StartsWith("INSERT INTO brew.ingredient_reference (", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            2,
            sqls.Count(s =>
                s.StartsWith("INSERT INTO brew.brew_usage_revision (", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            2,
            sqls.Count(s => s.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal))
        );
        Assert.Equal(
            0,
            sqls.Count(s => s.Contains("usage_ledger_allocation", StringComparison.Ordinal))
        );

        // Verify seeded parameter links match real fixture rows (v1 correction -> late-mapped usage rev2)
        var usageCmd = Assert.Single(
            commands,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_ingredient_usage (",
                    StringComparison.Ordinal
                )
        );
        var restoreCmd = Assert.Single(
            commands,
            c =>
                c.CommandText.StartsWith(
                    "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                    StringComparison.Ordinal
                )
        );
        var revCmds = commands
            .Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_usage_revision (",
                    StringComparison.Ordinal
                )
            )
            .ToArray();
        var seededUsageId = (Guid)GetParamValue(usageCmd, "id")!;
        Assert.Equal(2L, (long)GetParamValue(usageCmd, "concurrency_version")!);
        Assert.Equal(DBNull.Value, GetParamValue(usageCmd, "plan_ingredient_id"));
        var rev2Cmd = Assert.Single(revCmds, c => (int)GetParamValue(c, "revision_number")! == 2);
        var rev1Cmd = Assert.Single(revCmds, c => (int)GetParamValue(c, "revision_number")! == 1);
        Assert.Equal(seededUsageId, (Guid)GetParamValue(restoreCmd, "id")!);
        Assert.Equal(
            (Guid)GetParamValue(rev2Cmd, "id")!,
            (Guid)GetParamValue(restoreCmd, "current_revision_id")!
        );
        Assert.Equal(
            (DateTimeOffset)GetParamValue(rev2Cmd, "created_at")!,
            (DateTimeOffset)GetParamValue(usageCmd, "updated_at")!
        );

        // Typed jsonb parameter on brew_event metadata + v1 link verification
        var eventCmds = commands
            .Where(c =>
                c.CommandText.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
            )
            .ToArray();
        Assert.All(
            eventCmds,
            cmd =>
            {
                var metadataParam = cmd
                    .Parameters.Cast<Npgsql.NpgsqlParameter>()
                    .Single(p => p.ParameterName == "metadata");
                Assert.Equal(NpgsqlDbType.Jsonb, metadataParam.NpgsqlDbType);
            }
        );

        var v1EventCmd = Assert.Single(eventCmds, c => GetParamValue(c, "metadata") is string);
        Assert.Equal(seededUsageId, (Guid)GetParamValue(v1EventCmd, "usage_id")!);
        Assert.Equal(
            (Guid)GetParamValue(rev2Cmd, "operation_id")!,
            (Guid)GetParamValue(v1EventCmd, "operation_id")!
        );
        Assert.Equal(
            (DateTimeOffset)GetParamValue(rev2Cmd, "occurred_at")!,
            (DateTimeOffset)GetParamValue(v1EventCmd, "occurred_at")!
        );
        Assert.Equal(
            (DateTimeOffset)GetParamValue(rev2Cmd, "created_at")!,
            (DateTimeOffset)GetParamValue(v1EventCmd, "created_at")!
        );
        using (
            var metaDoc = System.Text.Json.JsonDocument.Parse(
                (string)GetParamValue(v1EventCmd, "metadata")!
            )
        )
        {
            var root = metaDoc.RootElement;
            Assert.Equal(
                ((Guid)GetParamValue(rev1Cmd, "id")!).ToString("D"),
                root.GetProperty("before").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                ((Guid)GetParamValue(rev2Cmd, "id")!).ToString("D"),
                root.GetProperty("after").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                System.Text.Json.JsonValueKind.Null,
                root.GetProperty("before").GetProperty("planIngredientId").ValueKind
            );
            Assert.Equal(
                System.Text.Json.JsonValueKind.Null,
                root.GetProperty("after").GetProperty("planIngredientId").ValueKind
            );
            Assert.Equal(
                ["notes"],
                root.GetProperty("changes").EnumerateObject().Select(p => p.Name).ToArray()
            );
        }

        // Existing base profile composite identities must contain the legacy event's exact FK targets.
        var baseKeys = CreateBaseFkKeys();
        Assert.Contains(
            new UsageKey(
                ReadFixtureIds.OwnerA,
                BrewPlanFixtureIds.Session1,
                SessionAnalysisFixtureIds.ExistingCorrectedUsage
            ),
            baseKeys.Usages.Keys
        );
        Assert.Contains(
            new OperationKey(
                ReadFixtureIds.OwnerA,
                SessionAnalysisFixtureIds.ExistingCorrectUsageOperation
            ),
            baseKeys.Operations
        );

        var legacyEventCmd = Assert.Single(eventCmds, c => GetParamValue(c, "metadata") is DBNull);
        Assert.Equal(
            SessionAnalysisFixtureIds.EventLegacyCorrection,
            (Guid)GetParamValue(legacyEventCmd, "id")!
        );
        Assert.Equal(
            SessionAnalysisFixtureIds.ExistingCorrectedUsage,
            (Guid)GetParamValue(legacyEventCmd, "usage_id")!
        );
        Assert.Equal(
            SessionAnalysisFixtureIds.ExistingCorrectUsageOperation,
            (Guid)GetParamValue(legacyEventCmd, "operation_id")!
        );

        // Verify every command's actual composite FK identities and restore predicate against preceding rows (and base profile).
        ValidateSessionAnalysisBatchFkOrder(commands, baseKeys);

        // No DDL / migration statements inside seed batch
        Assert.All(
            sqls,
            s =>
            {
                Assert.DoesNotContain("CREATE ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("ALTER ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("DROP ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("GRANT ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "__EFMigrationsHistory",
                    s,
                    StringComparison.OrdinalIgnoreCase
                );
            }
        );
    }

    [Fact]
    public void Seed_batch_fk_order_validator_rejects_specific_reordered_fk_violations()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        var original = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var baseKeys = CreateBaseFkKeys();

        // Baseline valid batch passes unchanged.
        ValidateSessionAnalysisBatchFkOrder(original, baseKeys);
        var p = ExtractExtensionBatchParts(original);

        // 1. V1 event before its usage (after both operations).
        List<Npgsql.NpgsqlBatchCommand> v1BeforeUsage =
        [
            .. p.Prefix,
            p.Op1,
            p.Op2,
            p.V1Event,
            p.Usage,
            p.Rev1,
            p.Rev2,
            p.Restore,
        ];
        var v1UsageEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(v1BeforeUsage, baseKeys)
        );
        Assert.Contains("brew_event.usage_id", v1UsageEx.Message, StringComparison.Ordinal);

        // 2. Second usage revision after usage current_revision_id restore.
        List<Npgsql.NpgsqlBatchCommand> rev2AfterRestore =
        [
            .. p.Prefix,
            p.Op1,
            p.Op2,
            p.Usage,
            p.Rev1,
            p.Restore,
            p.Rev2,
            p.V1Event,
        ];
        var rev2RestoreEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(rev2AfterRestore, baseKeys)
        );
        Assert.Contains(
            "brew_ingredient_usage.current_revision_id",
            rev2RestoreEx.Message,
            StringComparison.Ordinal
        );

        // 3a. rev2 before its own domain_operation (usage and rev1 already satisfied).
        List<Npgsql.NpgsqlBatchCommand> rev2BeforeOwnOp =
        [
            .. p.Prefix,
            p.Op1,
            p.Usage,
            p.Rev1,
            p.Rev2,
            p.Op2,
            p.Restore,
            p.V1Event,
        ];
        var rev2OpEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(rev2BeforeOwnOp, baseKeys)
        );
        Assert.Contains(
            "brew_usage_revision.operation_id",
            rev2OpEx.Message,
            StringComparison.Ordinal
        );

        // 3b. V1 event before its own domain_operation (usage already satisfied).
        List<Npgsql.NpgsqlBatchCommand> v1BeforeOwnOp =
        [
            .. p.Prefix,
            p.Op1,
            p.Usage,
            p.V1Event,
            p.Op2,
            p.Rev1,
            p.Rev2,
            p.Restore,
        ];
        var v1OpEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(v1BeforeOwnOp, baseKeys)
        );
        Assert.Contains("brew_event.operation_id", v1OpEx.Message, StringComparison.Ordinal);

        // 4. Legacy event fails explicitly when base usage or operation key is absent.
        var missingBaseUsageEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(
                original,
                new BaseFkKeys(new Dictionary<UsageKey, Guid?>(), baseKeys.Operations)
            )
        );
        Assert.Contains(
            "brew_event.usage_id",
            missingBaseUsageEx.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            SessionAnalysisFixtureIds.ExistingCorrectedUsage.ToString("D"),
            missingBaseUsageEx.Message,
            StringComparison.Ordinal
        );

        var missingBaseOpEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(
                original,
                new BaseFkKeys(baseKeys.Usages, new HashSet<OperationKey>())
            )
        );
        Assert.Contains(
            "brew_event.operation_id",
            missingBaseOpEx.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            SessionAnalysisFixtureIds.ExistingCorrectUsageOperation.ToString("D"),
            missingBaseOpEx.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Seed_batch_fk_order_validator_allows_usage_between_operations_and_rejects_fk_violations()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        var original = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var baseKeys = CreateBaseFkKeys();

        var p = ExtractExtensionBatchParts(original);

        // Swapped independent operations.
        ValidateSessionAnalysisBatchFkOrder(
            [.. p.Prefix, p.Op2, p.Op1, p.Usage, p.Rev1, p.Rev2, p.Restore, p.V1Event],
            baseKeys
        );

        // Usage interleaved between operations.
        ValidateSessionAnalysisBatchFkOrder(
            [.. p.Prefix, p.Op1, p.Usage, p.Op2, p.Rev1, p.Rev2, p.Restore, p.V1Event],
            baseKeys
        );

        // rev1 emitted before op2 (every FK satisfied).
        ValidateSessionAnalysisBatchFkOrder(
            [.. p.Prefix, p.Op1, p.Usage, p.Rev1, p.Op2, p.Rev2, p.Restore, p.V1Event],
            baseKeys
        );

        // V1 event before revisions with swapped operations.
        ValidateSessionAnalysisBatchFkOrder(
            [.. p.Prefix, p.Op2, p.Op1, p.Usage, p.V1Event, p.Rev1, p.Rev2, p.Restore],
            baseKeys
        );
    }

    [Fact]
    public void Seed_batch_fk_order_validator_rejects_composite_fk_mismatches_on_sibling_session_and_wrong_owner()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        var original = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var baseKeys = CreateBaseFkKeys();

        // 1. Legacy event keeps ExistingCorrectedUsage + ExistingCorrectUsageOperation, but switches
        // brew_session_id to real sibling Session2 of the same OwnerA.
        var legacyIdx = original.FindIndex(c =>
            c.CommandText.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
            && GetParamValue(c, "metadata") is DBNull
        );
        Assert.True(legacyIdx >= 0);
        var siblingSessionBatch = new List<Npgsql.NpgsqlBatchCommand>(original);
        siblingSessionBatch[legacyIdx] = CloneCommandWithOverrides(
            original[legacyIdx],
            ("brew_session_id", BrewPlanFixtureIds.Session2)
        );
        var siblingEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(siblingSessionBatch, baseKeys)
        );
        Assert.Contains("brew_event.usage_id", siblingEx.Message, StringComparison.Ordinal);

        // 2. Domain operation inserted under wrong owner (OwnerB) while Rev2/V1Event belong to OwnerA.
        var parts = ExtractExtensionBatchParts(original);
        var op2Idx = original.IndexOf(parts.Op2);
        Assert.True(op2Idx >= 0);
        var wrongOwnerOpBatch = new List<Npgsql.NpgsqlBatchCommand>(original);
        wrongOwnerOpBatch[op2Idx] = CloneCommandWithOverrides(
            parts.Op2,
            ("user_id", ReadFixtureIds.OwnerB)
        );
        var wrongOwnerOpEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(wrongOwnerOpBatch, baseKeys)
        );
        Assert.Contains(
            "brew_usage_revision.operation_id",
            wrongOwnerOpEx.Message,
            StringComparison.Ordinal
        );

        // 3. Legacy event under wrong owner (OwnerB) referencing OwnerA's base operation.
        var wrongOwnerEventBatch = new List<Npgsql.NpgsqlBatchCommand>(original);
        wrongOwnerEventBatch[legacyIdx] = CloneCommandWithOverrides(
            original[legacyIdx],
            ("user_id", ReadFixtureIds.OwnerB)
        );
        var wrongOwnerEventEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(wrongOwnerEventBatch, baseKeys)
        );
        Assert.Contains(
            "brew_event.operation_id",
            wrongOwnerEventEx.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Seed_batch_fk_order_validator_rejects_restore_update_predicate_mismatch_and_repeated_restore()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        var original = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var baseKeys = CreateBaseFkKeys();

        var restoreIdx = original.FindIndex(c =>
            c.CommandText.StartsWith(
                "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                StringComparison.Ordinal
            )
        );
        Assert.True(restoreIdx >= 0);

        // 1. All inserts valid; change ONLY UPDATE brew_session_id to sibling Session2.
        var wrongSessionRestoreBatch = new List<Npgsql.NpgsqlBatchCommand>(original);
        wrongSessionRestoreBatch[restoreIdx] = CloneCommandWithOverrides(
            original[restoreIdx],
            ("brew_session_id", BrewPlanFixtureIds.Session2)
        );
        var wrongSessionEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(wrongSessionRestoreBatch, baseKeys)
        );
        Assert.Contains(
            "brew_ingredient_usage.restore_predicate",
            wrongSessionEx.Message,
            StringComparison.Ordinal
        );

        // 2. Repeated restore UPDATE on an already non-null current_revision_id pointer must fail.
        var repeatedRestoreBatch = new List<Npgsql.NpgsqlBatchCommand>(original);
        repeatedRestoreBatch.Insert(
            restoreIdx + 1,
            CloneCommandWithOverrides(original[restoreIdx])
        );
        var repeatedEx = Assert.Throws<InvalidOperationException>(() =>
            ValidateSessionAnalysisBatchFkOrder(repeatedRestoreBatch, baseKeys)
        );
        Assert.Contains(
            "brew_ingredient_usage.restore_predicate",
            repeatedEx.Message,
            StringComparison.Ordinal
        );
    }

    private static Npgsql.NpgsqlBatchCommand CloneCommandWithOverrides(
        Npgsql.NpgsqlBatchCommand source,
        params (string Name, object Value)[] overrides
    )
    {
        var overrideMap = overrides.ToDictionary(o => o.Name, o => o.Value, StringComparer.Ordinal);
        var clone = new Npgsql.NpgsqlBatchCommand(source.CommandText);
        foreach (var param in source.Parameters.Cast<Npgsql.NpgsqlParameter>())
        {
            var value = overrideMap.TryGetValue(param.ParameterName, out var replacement)
                ? replacement
                : param.Value;
            clone.Parameters.Add(
                new Npgsql.NpgsqlParameter(param.ParameterName, param.NpgsqlDbType)
                {
                    Value = value,
                }
            );
        }

        return clone;
    }

    private sealed record ExtensionBatchParts(
        IReadOnlyList<Npgsql.NpgsqlBatchCommand> Prefix,
        Npgsql.NpgsqlBatchCommand Op1,
        Npgsql.NpgsqlBatchCommand Op2,
        Npgsql.NpgsqlBatchCommand Usage,
        Npgsql.NpgsqlBatchCommand Rev1,
        Npgsql.NpgsqlBatchCommand Rev2,
        Npgsql.NpgsqlBatchCommand Restore,
        Npgsql.NpgsqlBatchCommand V1Event
    );

    private static ExtensionBatchParts ExtractExtensionBatchParts(
        IReadOnlyList<Npgsql.NpgsqlBatchCommand> original
    )
    {
        var rev1 = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_usage_revision (",
                    StringComparison.Ordinal
                )
                && (int)GetParamValue(c, "revision_number")! == 1
        );
        var rev2 = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_usage_revision (",
                    StringComparison.Ordinal
                )
                && (int)GetParamValue(c, "revision_number")! == 2
        );
        var op1Id = (Guid)GetParamValue(rev1, "operation_id")!;
        var op2Id = (Guid)GetParamValue(rev2, "operation_id")!;
        Assert.NotEqual(op1Id, op2Id);
        var op1 = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.domain_operation (",
                    StringComparison.Ordinal
                )
                && (Guid)GetParamValue(c, "id")! == op1Id
        );
        var op2 = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.domain_operation (",
                    StringComparison.Ordinal
                )
                && (Guid)GetParamValue(c, "id")! == op2Id
        );
        var usageId = (Guid)GetParamValue(rev1, "usage_id")!;
        Assert.Equal(usageId, (Guid)GetParamValue(rev2, "usage_id")!);
        var usage = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_ingredient_usage (",
                    StringComparison.Ordinal
                )
                && (Guid)GetParamValue(c, "id")! == usageId
        );
        var restore = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith(
                    "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                    StringComparison.Ordinal
                )
                && (Guid)GetParamValue(c, "id")! == usageId
        );
        var v1Event = Assert.Single(
            original,
            c =>
                c.CommandText.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
                && GetParamValue(c, "metadata") is string
        );
        Assert.Equal(usageId, (Guid)GetParamValue(v1Event, "usage_id")!);
        Assert.Equal(op2Id, (Guid)GetParamValue(v1Event, "operation_id")!);

        var tracked = new HashSet<Npgsql.NpgsqlBatchCommand>(ReferenceEqualityComparer.Instance)
        {
            op1,
            op2,
            usage,
            rev1,
            rev2,
            restore,
            v1Event,
        };
        var prefix = original.Where(c => !tracked.Contains(c)).ToList();
        Assert.Equal(original.Count, prefix.Count + tracked.Count);
        return new ExtensionBatchParts(prefix, op1, op2, usage, rev1, rev2, restore, v1Event);
    }

    private static object? GetParamValue(Npgsql.NpgsqlBatchCommand cmd, string name) =>
        cmd.Parameters.Cast<Npgsql.NpgsqlParameter>().Single(p => p.ParameterName == name).Value;

    private readonly record struct OperationKey(Guid UserId, Guid OperationId);

    private readonly record struct UsageKey(Guid UserId, Guid BrewSessionId, Guid UsageId);

    private readonly record struct UsageRevisionFkKey(Guid UserId, Guid UsageId, Guid RevisionId);

    private sealed record BaseFkKeys(
        IReadOnlyDictionary<UsageKey, Guid?> Usages,
        IReadOnlySet<OperationKey> Operations
    );

    private static BaseFkKeys CreateBaseFkKeys()
    {
        var usages = BrewSessionDetailFixtureData
            .CreateUsages()
            .ToDictionary(
                u => new UsageKey(u.UserId, u.BrewSessionId, u.Id),
                u => u.CurrentRevisionId
            );
        var operations = BrewSessionDetailFixtureData
            .CreateOperations()
            .Select(o => new OperationKey(o.UserId, o.Id))
            .ToHashSet();
        return new BaseFkKeys(usages, operations);
    }

    private static void ValidateSessionAnalysisBatchFkOrder(
        IReadOnlyList<Npgsql.NpgsqlBatchCommand> commands,
        BaseFkKeys baseKeys
    )
    {
        var seenDocs = new HashSet<Guid>();
        var seenDocVersions = new Dictionary<Guid, Guid>();
        var seenOps = new HashSet<OperationKey>(baseKeys.Operations);
        var seenUsages = new Dictionary<UsageKey, Guid?>(baseKeys.Usages);
        var seenUsageRevisions = new HashSet<UsageRevisionFkKey>();

        foreach (var cmd in commands)
        {
            var sql = cmd.CommandText;
            if (sql.StartsWith("INSERT INTO brew.knowledge_document (", StringComparison.Ordinal))
            {
                var docId = (Guid)GetParamValue(cmd, "id")!;
                if (GetParamValue(cmd, "current_version_id") is not DBNull)
                {
                    throw new InvalidOperationException(
                        $"Two-phase violation [knowledge_document.current_version_id] id={docId}: expected initial NULL."
                    );
                }

                seenDocs.Add(docId);
            }
            else if (
                sql.StartsWith(
                    "INSERT INTO brew.knowledge_document_version (",
                    StringComparison.Ordinal
                )
            )
            {
                var verId = (Guid)GetParamValue(cmd, "id")!;
                var docId = (Guid)GetParamValue(cmd, "document_id")!;
                if (!seenDocs.Contains(docId))
                {
                    throw new InvalidOperationException(
                        $"FK violation [knowledge_document_version.document_id] version={verId} document={docId}."
                    );
                }

                seenDocVersions[verId] = docId;
            }
            else if (
                sql.StartsWith(
                    "UPDATE brew.knowledge_document SET current_version_id",
                    StringComparison.Ordinal
                )
            )
            {
                var docId = (Guid)GetParamValue(cmd, "id")!;
                var verId = (Guid)GetParamValue(cmd, "current_version_id")!;
                if (!seenDocs.Contains(docId))
                {
                    throw new InvalidOperationException(
                        $"FK violation [knowledge_document.id] restore document={docId}."
                    );
                }

                if (!seenDocVersions.TryGetValue(verId, out var ownerDocId) || ownerDocId != docId)
                {
                    throw new InvalidOperationException(
                        $"FK violation [knowledge_document.current_version_id] document={docId} version={verId}."
                    );
                }
            }
            else if (
                sql.StartsWith("INSERT INTO brew.ingredient_reference (", StringComparison.Ordinal)
            )
            {
                var refId = (Guid)GetParamValue(cmd, "id")!;
                if (GetParamValue(cmd, "source_document_version_id") is Guid sourceVerId)
                {
                    if (!seenDocVersions.ContainsKey(sourceVerId))
                    {
                        throw new InvalidOperationException(
                            $"FK violation [ingredient_reference.source_document_version_id] ref={refId} version={sourceVerId}."
                        );
                    }
                }
            }
            else if (
                sql.StartsWith("INSERT INTO brew.domain_operation (", StringComparison.Ordinal)
            )
            {
                var userId = (Guid)GetParamValue(cmd, "user_id")!;
                var opId = (Guid)GetParamValue(cmd, "id")!;
                seenOps.Add(new OperationKey(userId, opId));
            }
            else if (
                sql.StartsWith("INSERT INTO brew.brew_ingredient_usage (", StringComparison.Ordinal)
            )
            {
                var userId = (Guid)GetParamValue(cmd, "user_id")!;
                var sessionId = (Guid)GetParamValue(cmd, "brew_session_id")!;
                var usageId = (Guid)GetParamValue(cmd, "id")!;
                if (GetParamValue(cmd, "current_revision_id") is not DBNull)
                {
                    throw new InvalidOperationException(
                        $"Two-phase violation [brew_ingredient_usage.current_revision_id] usage={usageId}: expected initial NULL."
                    );
                }

                seenUsages[new UsageKey(userId, sessionId, usageId)] = null;
            }
            else if (
                sql.StartsWith("INSERT INTO brew.brew_usage_revision (", StringComparison.Ordinal)
            )
            {
                var revId = (Guid)GetParamValue(cmd, "id")!;
                var userId = (Guid)GetParamValue(cmd, "user_id")!;
                var sessionId = (Guid)GetParamValue(cmd, "brew_session_id")!;
                var usageId = (Guid)GetParamValue(cmd, "usage_id")!;
                var opId = (Guid)GetParamValue(cmd, "operation_id")!;
                if (!seenUsages.ContainsKey(new UsageKey(userId, sessionId, usageId)))
                {
                    throw new InvalidOperationException(
                        $"FK violation [brew_usage_revision.usage_id] revision={revId} user={userId} session={sessionId} usage={usageId}."
                    );
                }

                if (!seenOps.Contains(new OperationKey(userId, opId)))
                {
                    throw new InvalidOperationException(
                        $"FK violation [brew_usage_revision.operation_id] revision={revId} user={userId} operation={opId}."
                    );
                }

                seenUsageRevisions.Add(new UsageRevisionFkKey(userId, usageId, revId));
            }
            else if (
                sql.StartsWith(
                    "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                    StringComparison.Ordinal
                )
            )
            {
                var userId = (Guid)GetParamValue(cmd, "user_id")!;
                var sessionId = (Guid)GetParamValue(cmd, "brew_session_id")!;
                var usageId = (Guid)GetParamValue(cmd, "id")!;
                var targetRevId = (Guid)GetParamValue(cmd, "current_revision_id")!;
                var usageKey = new UsageKey(userId, sessionId, usageId);
                var matchedCount =
                    seenUsages.TryGetValue(usageKey, out var currentRevId) && currentRevId is null
                        ? 1
                        : 0;
                if (matchedCount != 1)
                {
                    throw new InvalidOperationException(
                        $"Restore predicate violation [brew_ingredient_usage.restore_predicate] expected 1 row with current_revision_id IS NULL, matched {matchedCount} for user={userId} session={sessionId} usage={usageId}."
                    );
                }

                if (
                    !seenUsageRevisions.Contains(
                        new UsageRevisionFkKey(userId, usageId, targetRevId)
                    )
                )
                {
                    throw new InvalidOperationException(
                        $"FK violation [brew_ingredient_usage.current_revision_id] user={userId} usage={usageId} revision={targetRevId}."
                    );
                }

                seenUsages[usageKey] = targetRevId;
            }
            else if (sql.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal))
            {
                var eventId = (Guid)GetParamValue(cmd, "id")!;
                var userId = (Guid)GetParamValue(cmd, "user_id")!;
                var sessionId = (Guid)GetParamValue(cmd, "brew_session_id")!;
                var opId = (Guid)GetParamValue(cmd, "operation_id")!;
                if (!seenOps.Contains(new OperationKey(userId, opId)))
                {
                    throw new InvalidOperationException(
                        $"FK violation [brew_event.operation_id] event={eventId} user={userId} operation={opId}."
                    );
                }

                if (
                    GetParamValue(cmd, "usage_id") is Guid usageId
                    && !seenUsages.ContainsKey(new UsageKey(userId, sessionId, usageId))
                )
                {
                    throw new InvalidOperationException(
                        $"FK violation [brew_event.usage_id] event={eventId} user={userId} session={sessionId} usage={usageId}."
                    );
                }
            }
            else
            {
                throw new InvalidOperationException($"Unexpected batch command: {sql}");
            }
        }
    }

    [Fact]
    public async Task Seed_checks_null_arguments_and_cancellation()
    {
        var seed = new SessionAnalysisGetSeed();
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            seed.SeedAllAsync(null!, new Npgsql.NpgsqlConnection())
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using var conn = new Npgsql.NpgsqlConnection();
        var options =
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<BrewBotApp.Infrastructure.Persistence.BrewBotDbContext>()
                .UseNpgsql(conn, contextOwnsConnection: false)
                .Options;
        await using var db = new BrewBotApp.Infrastructure.Persistence.BrewBotDbContext(options);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            seed.SeedAllAsync(db, conn, cts.Token)
        );
    }
}
