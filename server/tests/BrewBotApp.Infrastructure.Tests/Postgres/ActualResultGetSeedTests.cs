using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetSeedTests
{
    [Fact]
    public void Seed_verifies_assembly_migrations_against_exact_two_profile_migrations()
    {
        var seed = new ActualResultGetSeed();
        Assert.Equal(
            ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
            seed.GetExpectedMigrations()
        );

        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=synthetic;Username=synthetic")
            .Options;
        using var context = new BrewBotDbContext(options);
        var assemblyMigrations = context.Database.GetMigrations().ToArray();

        seed.VerifyAssemblyMigrations([
            "20261007192548_InitialFullSchema",
            "20261215090725_ActualResultInputs",
        ]);
        seed.VerifyAssemblyMigrations(assemblyMigrations);

        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations(["20261007192548_InitialFullSchema"])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261229113734_SessionReminderSteps",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261216000000_UnexpectedThird",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230000000_UnexpectedFourth",
            ])
        );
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
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231040645_AiQuotaReservation",
                "20261231103857_TelegramReceiptOutboxLink",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231040645_AiQuotaReservation",
                "20261231085617_TelegramReceiptOutboxLink",
                "20261231103857_InventoryReceiptJournal",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261230194522_TelegramReplyOutbox",
                "20261231085617_InventoryReceiptJournal",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
                "20261231040645_AiQuotaReservation",
            ])
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            seed.VerifyAssemblyMigrations([
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261230194522_TelegramReplyOutbox",
            ])
        );
    }

    [Fact]
    public void Seed_reuses_all_five_predecessor_batch_factories_in_dependency_order_plus_owner_c()
    {
        var seed = new ActualResultGetSeed();
        var batches = seed.CreateExtensionBatches();

        Assert.Equal(6, batches.Count);

        var expectedCounts = new[]
        {
            new BrewPlanFixtureBatchFactory().CreateBatch().BatchCommands.Count,
            new BrewPlanResourcesFixtureBatchFactory().CreateBatch().BatchCommands.Count,
            new BrewSessionDetailFixtureBatchFactory().CreateBatch().BatchCommands.Count,
            new BrewMeasurementFixtureBatchFactory().CreateBatch().BatchCommands.Count,
            new InventoryHistoryFixtureBatchFactory().CreateBatch().BatchCommands.Count,
            seed.CreateOwnerCBatch().BatchCommands.Count,
        };

        Assert.Equal(expectedCounts, batches.Select(batch => batch.BatchCommands.Count));

        foreach (var batch in batches)
        {
            foreach (var command in batch.BatchCommands)
            {
                Assert.DoesNotContain(
                    "DISABLE TRIGGER",
                    command.CommandText,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain(
                    "session_replication_role",
                    command.CommandText,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain(
                    "DROP CONSTRAINT",
                    command.CommandText,
                    StringComparison.OrdinalIgnoreCase
                );
            }
        }
    }

    [Fact]
    public void OwnerC_batch_covers_all_actual_result_rows_and_preserves_immediate_fk_order()
    {
        var seed = new ActualResultGetSeed();
        var batch = seed.CreateOwnerCBatch();
        var sqls = batch
            .BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>()
            .Select(c => c.CommandText)
            .ToList();

        Assert.Equal(
            ActualResultFixtureData.CreateCalculations().Count,
            sqls.Count(sql =>
                sql.StartsWith("INSERT INTO brew.brew_calculation ", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            ActualResultGetSnapshot.ExpectedOwnerCCalculations,
            sqls.Count(sql =>
                sql.StartsWith("INSERT INTO brew.brew_calculation ", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            ActualResultGetSnapshot.ExpectedOwnerCMeasurementInputs,
            sqls.Count(sql =>
                sql.StartsWith(
                    "INSERT INTO brew.calculation_measurement_input ",
                    StringComparison.Ordinal
                )
            )
        );
        Assert.Equal(
            ActualResultGetSnapshot.ExpectedOwnerCUsageInputs,
            sqls.Count(sql =>
                sql.StartsWith(
                    "INSERT INTO brew.calculation_usage_input ",
                    StringComparison.Ordinal
                )
            )
        );

        // Verify immediate FK ordering:
        // 1. recipe inserted with Proposed / NULL current_version_id -> recipe_version -> UPDATE recipe
        var idxRecipeInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.recipe ", StringComparison.Ordinal)
        );
        var idxRecipeVersionInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.recipe_version ", StringComparison.Ordinal)
        );
        var idxRecipeUpdate = sqls.FindIndex(sql =>
            sql.StartsWith("UPDATE brew.recipe ", StringComparison.Ordinal)
        );
        Assert.True(idxRecipeInsert >= 0 && idxRecipeInsert < idxRecipeVersionInsert);
        Assert.True(idxRecipeVersionInsert < idxRecipeUpdate);

        // 2. brew_plan -> brew_plan_revision -> UPDATE brew_plan frozen_revision_id
        var idxPlanInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.brew_plan ", StringComparison.Ordinal)
        );
        var idxPlanRevInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.brew_plan_revision ", StringComparison.Ordinal)
        );
        var idxPlanFreezeUpdate = sqls.FindIndex(sql =>
            sql.StartsWith("UPDATE brew.brew_plan ", StringComparison.Ordinal)
        );
        Assert.True(idxPlanInsert >= 0 && idxPlanInsert < idxPlanRevInsert);
        Assert.True(idxPlanRevInsert < idxPlanFreezeUpdate);

        // 3. brew_session (NULL boil_step_id, NULL current_calculation_id) -> brew_session_step -> UPDATE brew_session boil_step_id
        var idxSessionInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.brew_session ", StringComparison.Ordinal)
        );
        var idxSessionStepInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.brew_session_step ", StringComparison.Ordinal)
        );
        var idxBoilStepUpdate = sqls.FindIndex(sql =>
            sql.Contains("SET boil_step_id", StringComparison.Ordinal)
        );
        Assert.True(idxSessionInsert >= 0 && idxSessionInsert < idxSessionStepInsert);
        Assert.True(idxSessionStepInsert < idxBoilStepUpdate);

        // 4. brew_calculation -> UPDATE brew_session current_calculation_id
        var idxCalcInsert = sqls.FindIndex(sql =>
            sql.StartsWith("INSERT INTO brew.brew_calculation ", StringComparison.Ordinal)
        );
        var idxCurrentCalcUpdate = sqls.FindIndex(sql =>
            sql.Contains("SET current_calculation_id", StringComparison.Ordinal)
        );
        Assert.True(idxCalcInsert > idxBoilStepUpdate);
        Assert.True(idxCalcInsert < idxCurrentCalcUpdate);

        // Verify recipe insert uses NULL current_version_id and session insert uses NULL boil_step_id and current_calculation_id
        var recipeCmd = batch.BatchCommands[idxRecipeInsert];
        Assert.Equal(DBNull.Value, recipeCmd.Parameters["current_version_id"].Value);
        Assert.Equal("Proposed", recipeCmd.Parameters["state"].Value);

        var sessionCmd = batch.BatchCommands[idxSessionInsert];
        Assert.Equal(DBNull.Value, sessionCmd.Parameters["boil_step_id"].Value);
        Assert.Equal(DBNull.Value, sessionCmd.Parameters["current_calculation_id"].Value);
    }

    [Fact]
    public void ReadTestDatabaseSettings_Create_and_ReadSettingsPublisher_bind_actual_results_profile()
    {
        var settings = ReadTestDatabaseSettings.Create(
            "Host=127.0.0.1;Port=5432;Database=bbget_22222222222222222222222222222222;Username=bbgetr_22222222222222222222222222222222;Password=synthetic",
            "22222222222222222222222222222222",
            102,
            202,
            "7400000000000000001",
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            ActualResultGetSnapshot.TargetProfileId
        );

        Assert.Equal(ActualResultGetSnapshot.TargetProfileId, settings.FixtureProfileId);
    }

    [Fact]
    public async Task ReadSettingsPublisher_PublishAsync_publishes_synthetic_file_and_reads_back_actual_results_profile()
    {
        var repoRoot = ActualResultGetPaths.FindRepositoryRoot();
        var tempDir = Path.Combine(
            repoRoot,
            ".artifacts",
            "APP-MES-08C-GET-PROVISION-C1",
            "publish-profile-" + Guid.NewGuid().ToString("N")
        );
        var settingsPath = Path.Combine(tempDir, ".env.get-tests.local");
        try
        {
            await ReadSettingsPublisher.PublishAsync(
                settingsPath,
                "Host=127.0.0.1;Port=5432;Database=bbget_22222222222222222222222222222222;Username=bbgetr_22222222222222222222222222222222;Password=synthetic_pass",
                "22222222222222222222222222222222",
                102,
                202,
                "7400000000000000001",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                CancellationToken.None,
                ActualResultGetSnapshot.TargetProfileId
            );

            var loaded = ReadTestDatabaseSettings.FromSources(null, null, settingsPath);
            Assert.Equal(ActualResultGetSnapshot.TargetProfileId, loaded.FixtureProfileId);
            Assert.Equal("22222222222222222222222222222222", loaded.Generation);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public void ValidateAffectedRows_rejects_zero_and_two_even_when_sum_matches_command_count()
    {
        ActualResultGetSeed.ValidateAffectedRows([1, 1], 2);

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetSeed.ValidateAffectedRows([0, 2], 2)
        );
        Assert.Equal("UnexpectedAffectedRowCount", ex.FailureKind);

        var countEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetSeed.ValidateAffectedRows([1], 2)
        );
        Assert.Equal("UnexpectedAffectedRowCount", countEx.FailureKind);
    }

    [Fact]
    public void OwnerC_batch_binds_temperature_c_and_calibration_temperature_c_for_all_seven_measurement_revisions()
    {
        var seed = new ActualResultGetSeed();
        using var batch = seed.CreateOwnerCBatch();
        var revisionsById = ActualResultFixtureData
            .CreateMeasurementRevisions()
            .ToDictionary(r => r.Id);

        var insertCommands = batch
            .BatchCommands.Cast<NpgsqlBatchCommand>()
            .Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.measurement_revision ",
                    StringComparison.Ordinal
                )
            )
            .ToArray();

        Assert.Equal(7, revisionsById.Count);
        Assert.Equal(7, insertCommands.Length);

        var matchedIds = new HashSet<Guid>();
        var populatedCount = 0;
        var nullCount = 0;

        foreach (var command in insertCommands)
        {
            var (columns, values) = ParseInsertColumnsAndValues(
                command.CommandText,
                "measurement_revision"
            );
            var tempIdx = Array.IndexOf(columns, "temperature_c");
            var calTempIdx = Array.IndexOf(columns, "calibration_temperature_c");
            Assert.True(
                tempIdx >= 0,
                "INSERT INTO brew.measurement_revision is missing temperature_c."
            );
            Assert.True(
                calTempIdx >= 0,
                "INSERT INTO brew.measurement_revision is missing calibration_temperature_c."
            );
            Assert.Equal("@temperature_c", values[tempIdx]);
            Assert.Equal("@calibration_temperature_c", values[calTempIdx]);

            var id = Assert.IsType<Guid>(command.Parameters["id"].Value);
            Assert.True(matchedIds.Add(id), $"Duplicate measurement_revision id '{id}' in batch.");
            Assert.True(revisionsById.TryGetValue(id, out var sourceRow));

            var tempParam = command.Parameters["temperature_c"];
            var calTempParam = command.Parameters["calibration_temperature_c"];
            Assert.Equal(NpgsqlDbType.Numeric, tempParam.NpgsqlDbType);
            Assert.Equal(NpgsqlDbType.Numeric, calTempParam.NpgsqlDbType);

            if (sourceRow!.TemperatureC.HasValue)
            {
                Assert.Equal(20m, sourceRow.TemperatureC.Value);
                Assert.Equal(20m, sourceRow.CalibrationTemperatureC!.Value);
                Assert.Equal(sourceRow.TemperatureC.Value, tempParam.Value);
                Assert.Equal(sourceRow.CalibrationTemperatureC.Value, calTempParam.Value);
                populatedCount++;
            }
            else
            {
                Assert.Null(sourceRow.CalibrationTemperatureC);
                Assert.Equal(DBNull.Value, tempParam.Value);
                Assert.Equal(DBNull.Value, calTempParam.Value);
                nullCount++;
            }
        }

        Assert.Equal(6, populatedCount);
        Assert.Equal(1, nullCount);
    }

    [Fact]
    public void AddMeasurementRevision_distinguishes_temperature_c_from_calibration_temperature_c_and_preserves_nulls()
    {
        var template = ActualResultFixtureData.CreateMeasurementRevisions()[0];
        var distinctRow = new MeasurementRevisionRow
        {
            Id = Guid.Parse("00000099-0000-0000-0000-000000000101"),
            UserId = template.UserId,
            MeasurementId = template.MeasurementId,
            BrewSessionId = template.BrewSessionId,
            RevisionNumber = 99,
            OperationId = template.OperationId,
            RawValue = template.RawValue,
            RawUnit = template.RawUnit,
            Stage = template.Stage,
            Method = template.Method,
            TemperatureC = 18m,
            CalibrationTemperatureC = 20m,
            ObservedOn = template.ObservedOn,
            ObservedAt = template.ObservedAt,
            ObservedTimeZone = template.ObservedTimeZone,
            TimePrecision = template.TimePrecision,
            FermentationContext = template.FermentationContext,
            IsVoid = false,
            CreatedAt = template.CreatedAt,
        };
        var nullRow = new MeasurementRevisionRow
        {
            Id = Guid.Parse("00000099-0000-0000-0000-000000000102"),
            UserId = template.UserId,
            MeasurementId = template.MeasurementId,
            BrewSessionId = template.BrewSessionId,
            RevisionNumber = 100,
            OperationId = template.OperationId,
            RawValue = 21000m,
            RawUnit = "ml",
            Stage = template.Stage,
            Method = "SightGlass",
            TemperatureC = null,
            CalibrationTemperatureC = null,
            ObservedOn = template.ObservedOn,
            ObservedAt = template.ObservedAt,
            ObservedTimeZone = template.ObservedTimeZone,
            TimePrecision = template.TimePrecision,
            FermentationContext = template.FermentationContext,
            IsVoid = false,
            CreatedAt = template.CreatedAt,
        };

        var sampleOnlyNullRow = new MeasurementRevisionRow
        {
            Id = Guid.Parse("00000099-0000-0000-0000-000000000103"),
            UserId = template.UserId,
            MeasurementId = template.MeasurementId,
            BrewSessionId = template.BrewSessionId,
            RevisionNumber = 101,
            OperationId = template.OperationId,
            RawValue = template.RawValue,
            RawUnit = template.RawUnit,
            Stage = template.Stage,
            Method = template.Method,
            TemperatureC = null,
            CalibrationTemperatureC = 20m,
            ObservedOn = template.ObservedOn,
            ObservedAt = template.ObservedAt,
            ObservedTimeZone = template.ObservedTimeZone,
            TimePrecision = template.TimePrecision,
            FermentationContext = template.FermentationContext,
            IsVoid = false,
            CreatedAt = template.CreatedAt,
        };
        var calibrationOnlyNullRow = new MeasurementRevisionRow
        {
            Id = Guid.Parse("00000099-0000-0000-0000-000000000104"),
            UserId = template.UserId,
            MeasurementId = template.MeasurementId,
            BrewSessionId = template.BrewSessionId,
            RevisionNumber = 102,
            OperationId = template.OperationId,
            RawValue = template.RawValue,
            RawUnit = template.RawUnit,
            Stage = template.Stage,
            Method = template.Method,
            TemperatureC = 18m,
            CalibrationTemperatureC = null,
            ObservedOn = template.ObservedOn,
            ObservedAt = template.ObservedAt,
            ObservedTimeZone = template.ObservedTimeZone,
            TimePrecision = template.TimePrecision,
            FermentationContext = template.FermentationContext,
            IsVoid = false,
            CreatedAt = template.CreatedAt,
        };

        using var batch = new NpgsqlBatch { EnableErrorBarriers = false };
        ActualResultGetSeed.AddMeasurementRevision(batch, distinctRow);
        ActualResultGetSeed.AddMeasurementRevision(batch, nullRow);
        ActualResultGetSeed.AddMeasurementRevision(batch, sampleOnlyNullRow);
        ActualResultGetSeed.AddMeasurementRevision(batch, calibrationOnlyNullRow);

        Assert.Equal(4, batch.BatchCommands.Count);

        var distinctCmd = (NpgsqlBatchCommand)batch.BatchCommands[0];
        var (distinctCols, distinctVals) = ParseInsertColumnsAndValues(
            distinctCmd.CommandText,
            "measurement_revision"
        );
        Assert.Equal("@temperature_c", distinctVals[Array.IndexOf(distinctCols, "temperature_c")]);
        Assert.Equal(
            "@calibration_temperature_c",
            distinctVals[Array.IndexOf(distinctCols, "calibration_temperature_c")]
        );
        Assert.Equal(NpgsqlDbType.Numeric, distinctCmd.Parameters["temperature_c"].NpgsqlDbType);
        Assert.Equal(
            NpgsqlDbType.Numeric,
            distinctCmd.Parameters["calibration_temperature_c"].NpgsqlDbType
        );
        Assert.Equal(18m, distinctCmd.Parameters["temperature_c"].Value);
        Assert.Equal(20m, distinctCmd.Parameters["calibration_temperature_c"].Value);

        var nullCmd = (NpgsqlBatchCommand)batch.BatchCommands[1];
        Assert.Equal(NpgsqlDbType.Numeric, nullCmd.Parameters["temperature_c"].NpgsqlDbType);
        Assert.Equal(
            NpgsqlDbType.Numeric,
            nullCmd.Parameters["calibration_temperature_c"].NpgsqlDbType
        );
        Assert.Equal(DBNull.Value, nullCmd.Parameters["temperature_c"].Value);
        Assert.Equal(DBNull.Value, nullCmd.Parameters["calibration_temperature_c"].Value);

        var sampleOnlyNullCmd = (NpgsqlBatchCommand)batch.BatchCommands[2];
        Assert.Equal(
            NpgsqlDbType.Numeric,
            sampleOnlyNullCmd.Parameters["temperature_c"].NpgsqlDbType
        );
        Assert.Equal(
            NpgsqlDbType.Numeric,
            sampleOnlyNullCmd.Parameters["calibration_temperature_c"].NpgsqlDbType
        );
        Assert.Equal(DBNull.Value, sampleOnlyNullCmd.Parameters["temperature_c"].Value);
        Assert.Equal(20m, sampleOnlyNullCmd.Parameters["calibration_temperature_c"].Value);

        var calibrationOnlyNullCmd = (NpgsqlBatchCommand)batch.BatchCommands[3];
        Assert.Equal(
            NpgsqlDbType.Numeric,
            calibrationOnlyNullCmd.Parameters["temperature_c"].NpgsqlDbType
        );
        Assert.Equal(
            NpgsqlDbType.Numeric,
            calibrationOnlyNullCmd.Parameters["calibration_temperature_c"].NpgsqlDbType
        );
        Assert.Equal(18m, calibrationOnlyNullCmd.Parameters["temperature_c"].Value);
        Assert.Equal(
            DBNull.Value,
            calibrationOnlyNullCmd.Parameters["calibration_temperature_c"].Value
        );
    }

    private static (string[] Columns, string[] Values) ParseInsertColumnsAndValues(
        string sql,
        string tableName
    )
    {
        var match = Regex.Match(
            sql,
            $@"^INSERT INTO brew\.{Regex.Escape(tableName)} \((?<cols>[^)]+)\) VALUES \((?<vals>[^)]+)\)$",
            RegexOptions.CultureInvariant
        );
        Assert.True(match.Success, $"Unexpected INSERT SQL format for '{tableName}': {sql}");
        var cols = match
            .Groups["cols"]
            .Value.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
            );
        var vals = match
            .Groups["vals"]
            .Value.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
            );
        Assert.Equal(cols.Length, vals.Length);
        return (cols, vals);
    }
}
