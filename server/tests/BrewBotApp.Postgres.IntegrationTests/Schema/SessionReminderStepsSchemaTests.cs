using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class SessionReminderStepsSchemaTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";

    [Fact]
    public async Task Upgrading_from_second_migration_preserves_null_pointers_enforces_composite_fks_and_notification_checks_without_affecting_boil()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        var ids = await SeedSecondMigrationRowsAsync(lease.RuntimeDataSource);

        await MigrateWithGateAsync(lease, migrationOptions, sessionReminderStepsMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // 1. Existing session row has NULL for all three new pointers while independent boil_step_id is preserved
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var session = await verify
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.Session1Id);
            Assert.Equal(ids.BoilStep1Id, session.BoilStepId);
            Assert.Null(session.MashInStepId);
            Assert.Null(session.MashOutStepId);
            Assert.Null(session.GravityCheckStepId);
        }

        // 2. Valid same-owner, same-session targets persist; independent boil_step_id remains unaffected
        await using (var write = new BrewBotDbContext(runtimeOptions))
        {
            var session = await write
                .Set<BrewSessionRow>()
                .SingleAsync(row => row.Id == ids.Session1Id);
            session.MashInStepId = ids.MashInStep1Id;
            session.MashOutStepId = ids.MashOutStep1Id;
            session.GravityCheckStepId = ids.GravityCheckStep1Id;
            await write.SaveChangesAsync();
        }

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var session = await verify
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.Session1Id);
            Assert.Equal(ids.BoilStep1Id, session.BoilStepId);
            Assert.Equal(ids.MashInStep1Id, session.MashInStepId);
            Assert.Equal(ids.MashOutStep1Id, session.MashOutStepId);
            Assert.Equal(ids.GravityCheckStep1Id, session.GravityCheckStepId);
        }

        // 3. Cross-session (same owner) and cross-owner targets fail specifically on each new composite FK
        var fkCases = new (string Column, string ConstraintName)[]
        {
            ("mash_in_step_id", "fk_brew_session_user_id_id_mash_in_step_id"),
            ("mash_out_step_id", "fk_brew_session_user_id_id_mash_out_step_id"),
            ("gravity_check_step_id", "fk_brew_session_user_id_id_gravity_check_step_id"),
        };

        foreach (var (column, constraintName) in fkCases)
        {
            var crossSessionEx = await Assert.ThrowsAsync<PostgresException>(() =>
                UpdateSessionPointerAsync(
                    lease.RuntimeDataSource,
                    ids.Session1Id,
                    column,
                    ids.OtherSessionStepId
                )
            );
            Assert.Equal("23503", crossSessionEx.SqlState);
            Assert.Equal(constraintName, crossSessionEx.ConstraintName);

            var crossOwnerEx = await Assert.ThrowsAsync<PostgresException>(() =>
                UpdateSessionPointerAsync(
                    lease.RuntimeDataSource,
                    ids.Session1Id,
                    column,
                    ids.OtherOwnerStepId
                )
            );
            Assert.Equal("23503", crossOwnerEx.SqlState);
            Assert.Equal(constraintName, crossOwnerEx.ConstraintName);
        }

        // 4. Legal new notification kinds succeed
        await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "WaterSalts",
            ids.Plan1Id,
            ids.Session1Id,
            stepId: null,
            "WaterSalts:legal",
            ids.Now
        );
        await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "BoilGravity",
            ids.Plan1Id,
            ids.Session1Id,
            ids.BoilStep1Id,
            "BoilGravity:legal",
            ids.Now
        );
        await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "FinalWortGravity",
            ids.Plan1Id,
            ids.Session1Id,
            ids.GravityCheckStep1Id,
            "FinalWortGravity:legal",
            ids.Now
        );
        await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "IodineTest",
            ids.Plan1Id,
            ids.Session1Id,
            ids.MashOutStep1Id,
            "IodineTest:legal",
            ids.Now
        );

        // Existing kinds (e.g. Custom without session/step) remain unchanged
        await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "Custom",
            brewPlanId: null,
            brewSessionId: null,
            stepId: null,
            "Custom:legal",
            ids.Now
        );

        // 5. Illegal notification kinds/targets fail on exact CHECK constraints
        var waterSaltsWithStep = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertNotificationAsync(
                lease.RuntimeDataSource,
                ids.User1Id,
                "WaterSalts",
                ids.Plan1Id,
                ids.Session1Id,
                ids.MashInStep1Id,
                "WaterSalts:illegal-step",
                ids.Now
            )
        );
        Assert.Equal("23514", waterSaltsWithStep.SqlState);
        Assert.Equal("ck_notification_checkpoint_target", waterSaltsWithStep.ConstraintName);

        var waterSaltsWithoutSession = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertNotificationAsync(
                lease.RuntimeDataSource,
                ids.User1Id,
                "WaterSalts",
                ids.Plan1Id,
                brewSessionId: null,
                stepId: null,
                "WaterSalts:illegal-nosession",
                ids.Now
            )
        );
        Assert.Equal("23514", waterSaltsWithoutSession.SqlState);
        Assert.Equal("ck_notification_checkpoint_target", waterSaltsWithoutSession.ConstraintName);

        foreach (var stepKind in new[] { "BoilGravity", "FinalWortGravity", "IodineTest" })
        {
            var missingStepEx = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertNotificationAsync(
                    lease.RuntimeDataSource,
                    ids.User1Id,
                    stepKind,
                    ids.Plan1Id,
                    ids.Session1Id,
                    stepId: null,
                    $"{stepKind}:illegal-nostep",
                    ids.Now
                )
            );
            Assert.Equal("23514", missingStepEx.SqlState);
            Assert.Equal("ck_notification_checkpoint_target", missingStepEx.ConstraintName);
        }

        var unknownKindEx = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertNotificationAsync(
                lease.RuntimeDataSource,
                ids.User1Id,
                "UnknownKind",
                ids.Plan1Id,
                ids.Session1Id,
                stepId: null,
                "UnknownKind:illegal",
                ids.Now
            )
        );
        Assert.Equal("23514", unknownKindEx.SqlState);
        Assert.Equal("ck_notification_value_kind", unknownKindEx.ConstraintName);
    }

    [Fact]
    public async Task Lossy_downgrade_is_rejected_atomically_for_each_pointer_and_new_kind_alone_and_clean_down_up_preserves_data()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunId();

        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var migrationOptions = CreateMigrationOptions(lease);
        var runtimeOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(lease.RuntimeDataSource)
            .Options;

        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        var ids = await SeedSecondMigrationRowsAsync(lease.RuntimeDataSource);
        await MigrateWithGateAsync(lease, migrationOptions, sessionReminderStepsMigrationId);

        // 1. Each session pointer alone blocks downgrade atomically
        var pointerCases = new (string Column, Guid StepId)[]
        {
            ("mash_in_step_id", ids.MashInStep1Id),
            ("mash_out_step_id", ids.MashOutStep1Id),
            ("gravity_check_step_id", ids.GravityCheckStep1Id),
        };

        foreach (var (column, stepId) in pointerCases)
        {
            await UpdateSessionPointerAsync(
                lease.RuntimeDataSource,
                ids.Session1Id,
                column,
                stepId
            );

            await AssertDowngradeRejectedAsync(
                lease,
                migrationOptions,
                "non-null checkpoint step selections"
            );
            Assert.Equal(
                new[]
                {
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                },
                await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
            );

            await UpdateSessionPointerAsync(lease.RuntimeDataSource, ids.Session1Id, column, null);
        }

        // 2. New notification kind alone (with all 3 session pointers NULL) blocks downgrade atomically
        var waterSaltsId = await InsertNotificationAsync(
            lease.RuntimeDataSource,
            ids.User1Id,
            "WaterSalts",
            ids.Plan1Id,
            ids.Session1Id,
            stepId: null,
            "WaterSalts:downgrade-guard",
            ids.Now
        );

        await AssertDowngradeRejectedAsync(
            lease,
            migrationOptions,
            "new checkpoint notification kinds"
        );
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // Verify the row was NOT deleted by the rejected downgrade
        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var stored = await verify
                .Set<NotificationRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == waterSaltsId);
            Assert.Equal("WaterSalts", stored.Kind);
        }

        // 3. Remove new-kind notification (all 3 pointers already NULL, boil_step_id still set) -> clean Down succeeds
        await using (var conn = await lease.RuntimeDataSource.OpenConnectionAsync())
        await using (
            var cmd = new NpgsqlCommand("DELETE FROM brew.notification WHERE id = @id", conn)
        )
        {
            cmd.Parameters.AddWithValue("id", waterSaltsId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await MigrateWithGateAsync(lease, migrationOptions, actualResultInputsMigrationId);
        Assert.Equal(
            new[] { initialMigrationId, actualResultInputsMigrationId },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        // 4. Re-upgrade to third migration preserves existing session & boil_step_id
        await MigrateWithGateAsync(lease, migrationOptions, sessionReminderStepsMigrationId);
        Assert.Equal(
            new[]
            {
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
            },
            await ReadAppliedMigrationsAsync(lease.MigrationDataSource)
        );

        await using (var verify = new BrewBotDbContext(runtimeOptions))
        {
            var session = await verify
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == ids.Session1Id);
            Assert.Equal(ids.BoilStep1Id, session.BoilStepId);
            Assert.Null(session.MashInStepId);
            Assert.Null(session.MashOutStepId);
            Assert.Null(session.GravityCheckStepId);
        }
    }

    private sealed record SeedIds(
        Guid User1Id,
        Guid Plan1Id,
        Guid Session1Id,
        Guid BoilStep1Id,
        Guid MashInStep1Id,
        Guid MashOutStep1Id,
        Guid GravityCheckStep1Id,
        Guid OtherSessionStepId,
        Guid OtherOwnerStepId,
        DateTimeOffset Now
    );

    private static async Task<SeedIds> SeedSecondMigrationRowsAsync(NpgsqlDataSource dataSource)
    {
        var now = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        var s1 = await SeedSessionWithStepsAsync(dataSource, user1, now, stepCount: 4);
        var s2 = await SeedSessionWithStepsAsync(dataSource, user1, now, stepCount: 1);
        var otherOwner = await SeedSessionWithStepsAsync(dataSource, user2, now, stepCount: 1);

        // Set independent boil_step_id on session 1 while on migration 2
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE brew.brew_session SET boil_step_id = @boil WHERE id = @id",
            conn
        );
        cmd.Parameters.AddWithValue("boil", s1.StepIds[0]);
        cmd.Parameters.AddWithValue("id", s1.SessionId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());

        return new SeedIds(
            User1Id: user1,
            Plan1Id: s1.PlanId,
            Session1Id: s1.SessionId,
            BoilStep1Id: s1.StepIds[0],
            MashInStep1Id: s1.StepIds[1],
            MashOutStep1Id: s1.StepIds[2],
            GravityCheckStep1Id: s1.StepIds[3],
            OtherSessionStepId: s2.StepIds[0],
            OtherOwnerStepId: otherOwner.StepIds[0],
            Now: now
        );
    }

    private static async Task<(
        Guid PlanId,
        Guid SessionId,
        Guid[] StepIds
    )> SeedSessionWithStepsAsync(
        NpgsqlDataSource dataSource,
        Guid userId,
        DateTimeOffset now,
        int stepCount
    )
    {
        var opId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVerId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var stepIds = Enumerable.Range(0, stepCount).Select(_ => Guid.NewGuid()).ToArray();

        await using var conn = await dataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.app_user (id, display_name, is_admin, created_at, updated_at, concurrency_version) VALUES (@id, 'Tester', false, @now, @now, 1) ON CONFLICT (id) DO NOTHING",
            ("id", userId),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.domain_operation (id, user_id, kind, idempotency_key, request_hash, status, committed_at, created_at, updated_at, concurrency_version) VALUES (@id, @uid, 'Seed', @key, @hash, 'Committed', @now, @now, @now, 1)",
            ("id", opId),
            ("uid", userId),
            ("key", "seed-" + opId.ToString("N")),
            ("hash", new string('a', 64)),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.recipe (id, user_id, name, state, visibility, current_version_id, created_at, updated_at, concurrency_version) VALUES (@id, @uid, 'Recipe', 'Proposed', 'Private', NULL, @now, @now, 1)",
            ("id", recipeId),
            ("uid", userId),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.recipe_version (id, user_id, recipe_id, revision_number, name_snapshot, source_kind, proposal_operation_id, accepted_at, created_at) VALUES (@id, @uid, @rid, 1, 'Recipe', 'Manual', @op, @now, @now)",
            ("id", recipeVerId),
            ("uid", userId),
            ("rid", recipeId),
            ("op", opId),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "UPDATE brew.recipe SET current_version_id = @ver, state = 'Saved' WHERE id = @id",
            ("ver", recipeVerId),
            ("id", recipeId)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.brew_plan (id, user_id, source_recipe_version_id, source_recipe_name, name, status, schedule_precision, current_revision_id, created_at, updated_at, concurrency_version) VALUES (@id, @uid, @rv, 'Recipe', 'Plan', 'Planned', 'Unscheduled', @pr, @now, @now, 1)",
            ("id", planId),
            ("uid", userId),
            ("rv", recipeVerId),
            ("pr", planRevId),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.brew_plan_revision (id, user_id, brew_plan_id, source_recipe_version_id, revision_number, name_snapshot, operation_id, created_at) VALUES (@id, @uid, @pid, @rv, 1, 'Plan', @op, @now)",
            ("id", planRevId),
            ("uid", userId),
            ("pid", planId),
            ("rv", recipeVerId),
            ("op", opId),
            ("now", now)
        );
        await ExecAsync(
            conn,
            tx,
            "UPDATE brew.brew_plan SET frozen_at = @now, frozen_revision_id = @pr WHERE id = @id",
            ("now", now),
            ("pr", planRevId),
            ("id", planId)
        );
        await ExecAsync(
            conn,
            tx,
            "INSERT INTO brew.brew_session (id, user_id, brew_plan_id, plan_revision_id, status, started_at, reminders_enabled, created_at, updated_at, concurrency_version) VALUES (@id, @uid, @pid, @pr, 'Brewing', @now, true, @now, @now, 1)",
            ("id", sessionId),
            ("uid", userId),
            ("pid", planId),
            ("pr", planRevId),
            ("now", now)
        );

        for (var i = 0; i < stepIds.Length; i++)
        {
            await ExecAsync(
                conn,
                tx,
                "INSERT INTO brew.brew_session_step (id, user_id, brew_session_id, brew_plan_id, plan_revision_id, kind, name_snapshot, position, status, created_at, updated_at, concurrency_version) VALUES (@id, @uid, @sid, @pid, @pr, 'Timed', @name, @pos, 'Pending', @now, @now, 1)",
                ("id", stepIds[i]),
                ("uid", userId),
                ("sid", sessionId),
                ("pid", planId),
                ("pr", planRevId),
                ("name", $"Step {i + 1}"),
                ("pos", i + 1),
                ("now", now)
            );
        }

        await tx.CommitAsync();
        return (planId, sessionId, stepIds);
    }

    private static async Task UpdateSessionPointerAsync(
        NpgsqlDataSource dataSource,
        Guid sessionId,
        string column,
        Guid? stepId
    )
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            $"UPDATE brew.brew_session SET {column} = @step WHERE id = @id",
            conn
        );
        cmd.Parameters.AddWithValue("step", (object?)stepId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("id", sessionId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> InsertNotificationAsync(
        NpgsqlDataSource dataSource,
        Guid userId,
        string kind,
        Guid? brewPlanId,
        Guid? brewSessionId,
        Guid? stepId,
        string deduplicationKey,
        DateTimeOffset now
    )
    {
        var id = Guid.NewGuid();
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO brew.notification
                (id, user_id, kind, brew_plan_id, brew_session_id, step_id, deduplication_key, planned_at, schedule_generation, status, created_at, updated_at, concurrency_version)
            VALUES
                (@id, @uid, @kind, @pid, @sid, @step, @key, @now, 1, 'Pending', @now, @now, 1)
            """,
            conn
        );
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("uid", userId);
        cmd.Parameters.AddWithValue("kind", kind);
        cmd.Parameters.AddWithValue("pid", (object?)brewPlanId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("sid", (object?)brewSessionId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("step", (object?)stepId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("key", deduplicationKey);
        cmd.Parameters.AddWithValue("now", now);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task ExecAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task AssertDowngradeRejectedAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> migrationOptions,
        string expectedMessageFragment
    )
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                lease.ServerIdentity
            );
            await using var context = new BrewBotDbContext(migrationOptions);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(actualResultInputsMigrationId);
        });
        Assert.Equal("23514", ex.SqlState);
        Assert.Contains(expectedMessageFragment, ex.MessageText, StringComparison.Ordinal);
    }

    private static async Task MigrateWithGateAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> migrationOptions,
        string targetMigration
    )
    {
        await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        await using var context = new BrewBotDbContext(migrationOptions);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(targetMigration);
        await GrantRuntimeDmlAsync(lease.MigrationDataSource, lease.RoleName);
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

    private static DbContextOptions<BrewBotDbContext> CreateMigrationOptions(
        OwnedDatabaseLease lease
    ) =>
        new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                lease.MigrationDataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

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
}
