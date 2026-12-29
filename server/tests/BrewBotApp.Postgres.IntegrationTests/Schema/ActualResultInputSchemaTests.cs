using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class ActualResultInputSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";

    [Fact]
    public async Task Upgrading_from_initial_migration_preserves_existing_rows_with_null_provenance_and_enables_PreBoilGravity()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId!);
        var migrationOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

        await using (
            var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            )
        )
        {
            await using var context = new BrewBotDbContext(migrationOptions);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(initialMigrationId);
            await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
        }

        var ids = await SeedFirstReleaseRowsAsync(lease.RuntimeDataSource);

        await using (
            var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            )
        )
        {
            await using var context = new BrewBotDbContext(migrationOptions);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(actualResultInputsMigrationId);
            await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
        }

        var applied = await ReadAppliedMigrationsAsync(lease.MigrationDataSource);
        Assert.Equal(new[] { initialMigrationId, actualResultInputsMigrationId }, applied);

        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var session = await verify
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .Where(row => row.Id == ids.SessionId)
                .Select(row => new { row.Id, row.BoilStepId })
                .SingleAsync();
            Assert.Null(session.BoilStepId);

            var forecast = await verify
                .Set<BrewCalculationRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.ForecastCalculationId);
            Assert.Equal("ActualForecast", forecast.Scope);
            Assert.Null(forecast.BoilStepId);
            Assert.Null(forecast.BoilStepVersion);
            Assert.Null(forecast.BoilStepStatus);
            Assert.Null(forecast.BoilStartedAt);
            Assert.Null(forecast.BoilEndedAt);

            var legacyActual = await verify
                .Set<BrewCalculationRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.LegacyActualCalculationId);
            Assert.Equal("ActualResult", legacyActual.Scope);
            Assert.Null(legacyActual.BoilStepId);
            Assert.Null(legacyActual.BoilStepVersion);
            Assert.Null(legacyActual.BoilStepStatus);
            Assert.Null(legacyActual.BoilStartedAt);
            Assert.Null(legacyActual.BoilEndedAt);

            var legacyInputs = await verify
                .Set<CalculationMeasurementInputRow>()
                .AsNoTracking()
                .Where(row => row.CalculationId == ids.LegacyActualCalculationId)
                .ToListAsync();
            Assert.Equal(2, legacyInputs.Count);
            Assert.All(legacyInputs, input => Assert.Null(input.Role));

            var preBoilSelectionId = Guid.NewGuid();
            verify
                .Set<BrewMeasurementSelectionRow>()
                .Add(
                    new BrewMeasurementSelectionRow
                    {
                        Id = preBoilSelectionId,
                        UserId = ids.UserId,
                        BrewSessionId = ids.SessionId,
                        Role = "PreBoilGravity",
                        MeasurementId = ids.SecondMeasurementId,
                        OperationId = ids.OperationId,
                        CreatedAt = ids.Now,
                        UpdatedAt = ids.Now,
                        ConcurrencyVersion = 1,
                    }
                );
            await verify.SaveChangesAsync();

            var storedSelection = await verify
                .Set<BrewMeasurementSelectionRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == preBoilSelectionId);
            Assert.Equal("PreBoilGravity", storedSelection.Role);
        }
    }

    [Fact]
    public async Task Downgrading_with_null_provenance_legacy_rows_succeeds_and_Up_Down_Up_preserves_data()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);

        await MigrateWithGateAsync(lease, migrationOptions, initialMigrationId);
        var ids = await SeedFirstReleaseRowsAsync(lease.RuntimeDataSource);

        // Up -> Down -> Up with null provenance delta must succeed and preserve legacy rows
        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        Assert.Equal(
            new[] { initialMigrationId, actualResultInputsMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        await MigrateWithGateAsync(lease, migrationOptions, initialMigrationId);
        Assert.Equal(
            new[] { initialMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        Assert.Equal(
            new[] { initialMigrationId, actualResultInputsMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await using var verify = new BrewBotDbContext(runtimeOptions);
        var session = await verify
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .Where(row => row.Id == ids.SessionId)
            .Select(row => new { row.Id, row.BoilStepId })
            .SingleAsync();
        Assert.Null(session.BoilStepId);

        var legacyActual = await verify
            .Set<BrewCalculationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == ids.LegacyActualCalculationId);
        Assert.Equal("ActualResult", legacyActual.Scope);
        Assert.Null(legacyActual.BoilStepId);
        Assert.Null(legacyActual.BoilStepVersion);
        Assert.Null(legacyActual.BoilStepStatus);
        Assert.Null(legacyActual.BoilStartedAt);
        Assert.Null(legacyActual.BoilEndedAt);

        var legacyInputs = await verify
            .Set<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Where(row => row.CalculationId == ids.LegacyActualCalculationId)
            .ToListAsync();
        Assert.Equal(2, legacyInputs.Count);
        Assert.All(legacyInputs, input => Assert.Null(input.Role));

        var ogSelection = await verify
            .Set<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.BrewSessionId == ids.SessionId && row.Role == "OG");
        Assert.Equal(ids.UserId, ogSelection.UserId);
    }

    [Fact]
    public async Task Downgrading_rejects_standalone_PreBoilGravity_and_historical_provenance_after_clearing_selection_preserving_data_and_history()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, initialMigrationId);
        var ids = await SeedFirstReleaseRowsAsync(lease.RuntimeDataSource);
        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);

        // 1. Standalone PreBoilGravity selection (no other deltas: all 7 new columns remain NULL)
        var preBoilSelectionId = Guid.NewGuid();
        await using (var write = new BrewBotDbContext(runtimeOptions))
        {
            write
                .Set<BrewMeasurementSelectionRow>()
                .Add(
                    new BrewMeasurementSelectionRow
                    {
                        Id = preBoilSelectionId,
                        UserId = ids.UserId,
                        BrewSessionId = ids.SessionId,
                        Role = "PreBoilGravity",
                        MeasurementId = ids.SecondMeasurementId,
                        OperationId = ids.OperationId,
                        CreatedAt = ids.Now,
                        UpdatedAt = ids.Now,
                        ConcurrencyVersion = 1,
                    }
                );
            await write.SaveChangesAsync();
        }

        await AssertDowngradeRejectedAsync(lease, migrationOptions, "PreBoilGravity");
        Assert.Equal(
            new[] { initialMigrationId, actualResultInputsMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var stored = await verify
                .Set<BrewMeasurementSelectionRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == preBoilSelectionId);
            Assert.Equal("PreBoilGravity", stored.Role);
        }

        // 2. Clear PreBoilGravity selection and record historical provenance (boil step snapshot + session pointer + input role)
        var boilStart = ids.Now.AddMinutes(-60);
        var boilEnd = ids.Now;
        await using (var write = new BrewBotDbContext(runtimeOptions))
        {
            var sel = await write
                .Set<BrewMeasurementSelectionRow>()
                .SingleAsync(row => row.Id == preBoilSelectionId);
            write.Set<BrewMeasurementSelectionRow>().Remove(sel);

            var input = await write
                .Set<CalculationMeasurementInputRow>()
                .SingleAsync(row => row.Id == ids.FirstInputId);
            input.Role = "OG";

            var updatedSessionRows = await write
                .Set<BrewSessionRow>()
                .Where(row => row.Id == ids.SessionId)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(row => row.BoilStepId, ids.StepId)
                );
            Assert.Equal(1, updatedSessionRows);

            var calc = await write
                .Set<BrewCalculationRow>()
                .SingleAsync(row => row.Id == ids.LegacyActualCalculationId);
            calc.BoilStepId = ids.StepId;
            calc.BoilStepVersion = 1L;
            calc.BoilStepStatus = "Completed";
            calc.BoilStartedAt = boilStart;
            calc.BoilEndedAt = boilEnd;

            await write.SaveChangesAsync();
        }

        await AssertDowngradeRejectedAsync(
            lease,
            migrationOptions,
            "Cannot downgrade 20261215090725_ActualResultInputs"
        );

        Assert.Equal(
            new[] { initialMigrationId, actualResultInputsMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // Fresh context verification: all historical provenance preserved verbatim after rejected downgrade
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            Assert.False(
                await verify
                    .Set<BrewMeasurementSelectionRow>()
                    .AsNoTracking()
                    .AnyAsync(row => row.Role == "PreBoilGravity")
            );

            var storedSession = await verify
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .Where(row => row.Id == ids.SessionId)
                .Select(row => new { row.Id, row.BoilStepId })
                .SingleAsync();
            Assert.Equal(ids.StepId, storedSession.BoilStepId);

            var storedCalc = await verify
                .Set<BrewCalculationRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.LegacyActualCalculationId);
            Assert.Equal(ids.StepId, storedCalc.BoilStepId);
            Assert.Equal(1L, storedCalc.BoilStepVersion);
            Assert.Equal("Completed", storedCalc.BoilStepStatus);
            Assert.Equal(boilStart, storedCalc.BoilStartedAt);
            Assert.Equal(boilEnd, storedCalc.BoilEndedAt);

            var storedInput = await verify
                .Set<CalculationMeasurementInputRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.FirstInputId);
            Assert.Equal("OG", storedInput.Role);
        }
    }

    private static string RequireRunId()
    {
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        return runId!;
    }

    private static DbContextOptions<BrewBotDbContext> CreateMigrationOptions(
        OwnedDatabaseLease lease
    ) =>
        new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

    private static async Task MigrateWithGateAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> migrationOptions,
        string targetMigrationId
    )
    {
        await using var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using var context = new BrewBotDbContext(migrationOptions);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(targetMigrationId);
        await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
    }

    private static async Task AssertDowngradeRejectedAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> migrationOptions,
        string expectedMessageFragment
    )
    {
        await using var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using var context = new BrewBotDbContext(migrationOptions);
        var migrator = context.GetService<IMigrator>();
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            migrator.MigrateAsync(initialMigrationId)
        );
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        Assert.Contains(expectedMessageFragment, ex.MessageText, StringComparison.Ordinal);
    }

    private static async Task<SeededFirstReleaseIds> SeedFirstReleaseRowsAsync(
        NpgsqlDataSource runtimeDataSource
    )
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var userId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        var firstMeasurementId = Guid.NewGuid();
        var secondMeasurementId = Guid.NewGuid();
        var firstRevisionId = Guid.NewGuid();
        var secondRevisionId = Guid.NewGuid();
        var forecastCalcId = Guid.NewGuid();
        var legacyActualCalcId = Guid.NewGuid();
        var firstInputId = Guid.NewGuid();
        var secondInputId = Guid.NewGuid();
        var ogSelectionId = Guid.NewGuid();

        await using var connection = await runtimeDataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.app_user (id, display_name, is_admin, created_at, updated_at, concurrency_version)
            VALUES (@id, 'Upgrade fixture', false, @now, @now, 1)
            """,
            ("id", userId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.domain_operation (id, user_id, kind, idempotency_key, request_hash, status, committed_at, created_at, updated_at, concurrency_version)
            VALUES (@id, @user_id, 'UpgradeFixture', @key, @hash, 'Committed', @now, @now, @now, 1)
            """,
            ("id", operationId),
            ("user_id", userId),
            ("key", $"upgrade-{Guid.NewGuid():N}"),
            ("hash", new string('a', 64)),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.recipe (id, user_id, name, state, created_at, updated_at, concurrency_version)
            VALUES (@id, @user_id, 'Upgrade recipe', 'Proposed', @now, @now, 1)
            """,
            ("id", recipeId),
            ("user_id", userId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.recipe_version (id, user_id, recipe_id, revision_number, name_snapshot, source_kind, proposal_operation_id, created_at)
            VALUES (@id, @user_id, @recipe_id, 1, 'Upgrade recipe v1', 'Dialogue', @op_id, @now)
            """,
            ("id", recipeVersionId),
            ("user_id", userId),
            ("recipe_id", recipeId),
            ("op_id", operationId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_plan (id, user_id, source_recipe_version_id, source_recipe_name, name, status, frozen_at, created_at, updated_at, concurrency_version, current_revision_id, frozen_revision_id)
            VALUES (@id, @user_id, @rv_id, 'Upgrade recipe v1', 'Upgrade plan', 'Started', NULL, @now, @now, 1, @rev_id, NULL)
            """,
            ("id", planId),
            ("user_id", userId),
            ("rv_id", recipeVersionId),
            ("now", now),
            ("rev_id", planRevisionId)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_plan_revision (id, user_id, brew_plan_id, source_recipe_version_id, revision_number, name_snapshot, operation_id, created_at)
            VALUES (@id, @user_id, @plan_id, @rv_id, 1, 'Upgrade plan rev 1', @op_id, @now)
            """,
            ("id", planRevisionId),
            ("user_id", userId),
            ("plan_id", planId),
            ("rv_id", recipeVersionId),
            ("op_id", operationId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            UPDATE brew.brew_plan SET frozen_revision_id = @rev_id, frozen_at = @now WHERE id = @plan_id
            """,
            ("rev_id", planRevisionId),
            ("now", now),
            ("plan_id", planId)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_session (id, user_id, brew_plan_id, name, status, started_at, reminders_enabled, created_at, updated_at, concurrency_version, plan_revision_id)
            VALUES (@id, @user_id, @plan_id, 'Upgrade session', 'Brewing', @now, true, @now, @now, 1, @rev_id)
            """,
            ("id", sessionId),
            ("user_id", userId),
            ("plan_id", planId),
            ("now", now),
            ("rev_id", planRevisionId)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_session_step (id, user_id, brew_session_id, brew_plan_id, kind, name_snapshot, position, status, actual_start_at, actual_end_at, created_at, updated_at, concurrency_version, plan_revision_id)
            VALUES (@id, @user_id, @session_id, @plan_id, 'Timed', 'Boil', 1, 'Completed', @start_at, @end_at, @now, @now, 1, @rev_id)
            """,
            ("id", stepId),
            ("user_id", userId),
            ("session_id", sessionId),
            ("plan_id", planId),
            ("start_at", now),
            ("end_at", now.AddMinutes(60)),
            ("now", now),
            ("rev_id", planRevisionId)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_measurement (id, user_id, brew_session_id, kind, created_at, updated_at, concurrency_version)
            VALUES (@m1, @user_id, @session_id, 'Density', @now, @now, 1),
                   (@m2, @user_id, @session_id, 'Density', @now, @now, 1)
            """,
            ("m1", firstMeasurementId),
            ("m2", secondMeasurementId),
            ("user_id", userId),
            ("session_id", sessionId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.measurement_revision (id, user_id, measurement_id, brew_session_id, revision_number, operation_id, raw_value, raw_unit, stage, method, observed_on, observed_time_zone, time_precision, fermentation_context, is_void, created_at)
            VALUES (@r1, @user_id, @m1, @session_id, 1, @op_id, 1.050, 'SG', 'PostBoil', 'Hydrometer', DATE '2026-12-15', 'UTC', 'Date', 'BeforeAlcohol', false, @now),
                   (@r2, @user_id, @m2, @session_id, 1, @op_id, 1.044, 'SG', 'PreBoil', 'Hydrometer', DATE '2026-12-15', 'UTC', 'Date', 'BeforeAlcohol', false, @now)
            """,
            ("r1", firstRevisionId),
            ("r2", secondRevisionId),
            ("m1", firstMeasurementId),
            ("m2", secondMeasurementId),
            ("user_id", userId),
            ("session_id", sessionId),
            ("op_id", operationId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_measurement_selection (id, user_id, brew_session_id, role, measurement_id, operation_id, created_at, updated_at, concurrency_version)
            VALUES (@id, @user_id, @session_id, 'OG', @m1, @op_id, @now, @now, 1)
            """,
            ("id", ogSelectionId),
            ("user_id", userId),
            ("session_id", sessionId),
            ("m1", firstMeasurementId),
            ("op_id", operationId),
            ("now", now)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.brew_calculation (id, user_id, brew_plan_id, brew_session_id, scope, plan_version, session_version, engine_version, efficiency_source, missing_input_codes, created_at, plan_revision_id)
            VALUES (@c1, @user_id, @plan_id, @session_id, 'ActualForecast', 1, 1, '1.0.0', 'Unknown', '{}'::text[], @now, @rev_id),
                   (@c2, @user_id, @plan_id, @session_id, 'ActualResult', 1, 1, '1.0.0', 'Unknown', '{}'::text[], @now, @rev_id)
            """,
            ("c1", forecastCalcId),
            ("c2", legacyActualCalcId),
            ("user_id", userId),
            ("plan_id", planId),
            ("session_id", sessionId),
            ("now", now),
            ("rev_id", planRevisionId)
        );

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO brew.calculation_measurement_input (id, user_id, calculation_id, brew_session_id, measurement_revision_id, created_at)
            VALUES (@i1, @user_id, @calc_id, @session_id, @r1, @now),
                   (@i2, @user_id, @calc_id, @session_id, @r2, @now)
            """,
            ("i1", firstInputId),
            ("i2", secondInputId),
            ("user_id", userId),
            ("calc_id", legacyActualCalcId),
            ("session_id", sessionId),
            ("r1", firstRevisionId),
            ("r2", secondRevisionId),
            ("now", now)
        );

        await transaction.CommitAsync();

        return new SeededFirstReleaseIds(
            userId,
            operationId,
            sessionId,
            stepId,
            secondMeasurementId,
            forecastCalcId,
            legacyActualCalcId,
            firstInputId,
            now
        );
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task GrantRuntimeDmlAsync(
        NpgsqlDataSource migrationDataSource,
        string runtimeRole
    )
    {
        var role = "\"" + runtimeRole.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        await using var connection = await migrationDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"GRANT USAGE ON SCHEMA brew TO {role}; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA brew TO {role};",
            connection
        );
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string[]> ReadAppliedMigrationsAsync(
        NpgsqlDataSource migrationDataSource
    )
    {
        await using var connection = await migrationDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\" ASC",
            connection
        );
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids.ToArray();
    }

    private sealed record SeededFirstReleaseIds(
        Guid UserId,
        Guid OperationId,
        Guid SessionId,
        Guid StepId,
        Guid SecondMeasurementId,
        Guid ForecastCalculationId,
        Guid LegacyActualCalculationId,
        Guid FirstInputId,
        DateTimeOffset Now
    );
}
