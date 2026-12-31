using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentResourcesGetSeedTests
{
    [Fact]
    public void Seed_pins_expected_migrations_and_rejects_mismatched_assembly_migrations()
    {
        var seed = new EquipmentResourcesGetSeed();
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
    public void Provisioning_migration_target_resolves_equipment_resources_v1_with_pinned_two_migrations()
    {
        var manifest = EquipmentResourcesGetGuard.LoadAndVerifyTargetManifest();
        var plan = ReadProvisioningMigrationTarget.Resolve(
            ReadFixtureProfiles.EquipmentResourcesId,
            manifest,
            [
                "20261007192548_InitialFullSchema",
                "20261215090725_ActualResultInputs",
                "20261229113734_SessionReminderSteps",
            ],
            hasCustomSeedAction: true
        );

        Assert.Equal(ReadFixtureProfiles.EquipmentResourcesId, plan.ProfileId);
        Assert.Equal("20261215090725_ActualResultInputs", plan.TargetMigration);
        Assert.Equal(
            ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
            plan.ExpectedMigrations
        );
        Assert.True(plan.HasCustomSeedAction);

        Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.EquipmentResourcesId,
                manifest,
                [
                    "20261007192548_InitialFullSchema",
                    "20261215090725_ActualResultInputs",
                    "20261230000000_Unexpected",
                ],
                hasCustomSeedAction: true
            )
        );
    }

    [Fact]
    public void Seed_batch_inserts_in_deterministic_order_with_exact_typed_parameters()
    {
        var seed = new EquipmentResourcesGetSeed();
        using var batch = seed.CreateEquipmentResourcesBatch();
        var commands = batch.BatchCommands.Cast<NpgsqlBatchCommand>().ToList();

        Assert.Equal(8, commands.Count);

        var sqls = commands.Select(c => c.CommandText).ToList();
        var firstSettings = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.user_settings (", StringComparison.Ordinal)
        );
        var lastSettings = sqls.FindLastIndex(s =>
            s.StartsWith("INSERT INTO brew.user_settings (", StringComparison.Ordinal)
        );
        var firstUse = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_equipment_use (", StringComparison.Ordinal)
        );
        var lastUse = sqls.FindLastIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_equipment_use (", StringComparison.Ordinal)
        );
        var firstEvent = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.reservation_event (", StringComparison.Ordinal)
        );
        var lastEvent = sqls.FindLastIndex(s =>
            s.StartsWith("INSERT INTO brew.reservation_event (", StringComparison.Ordinal)
        );

        Assert.Equal(0, firstSettings);
        Assert.Equal(1, lastSettings);
        Assert.Equal(2, firstUse);
        Assert.Equal(4, lastUse);
        Assert.Equal(5, firstEvent);
        Assert.Equal(7, lastEvent);

        // Verify user_settings parameter types and values
        var ownerASettings = Assert.Single(
            commands.Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.user_settings (",
                    StringComparison.Ordinal
                )
            ),
            c => (Guid)GetParam(c, "id").Value! == EquipmentResourcesFixtureIds.OwnerAUserSettings
        );
        Assert.Equal(NpgsqlDbType.Uuid, GetParam(ownerASettings, "id").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Text, GetParam(ownerASettings, "time_zone").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Varchar, GetParam(ownerASettings, "language").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Varchar, GetParam(ownerASettings, "unit_system").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Varchar, GetParam(ownerASettings, "density_unit").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Varchar, GetParam(ownerASettings, "density_method").NpgsqlDbType);
        Assert.Equal(
            NpgsqlDbType.Uuid,
            GetParam(ownerASettings, "default_density_device_id").NpgsqlDbType
        );
        Assert.Equal(
            NpgsqlDbType.Boolean,
            GetParam(ownerASettings, "reminders_enabled").NpgsqlDbType
        );
        Assert.Equal(NpgsqlDbType.Integer, GetParam(ownerASettings, "repeat_seconds").NpgsqlDbType);
        Assert.Equal(
            NpgsqlDbType.Bigint,
            GetParam(ownerASettings, "concurrency_version").NpgsqlDbType
        );

        // Verify brew_equipment_use parameter types including nullable columns
        var activeFermenter = Assert.Single(
            commands.Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_equipment_use (",
                    StringComparison.Ordinal
                )
            ),
            c =>
                (Guid)GetParam(c, "id").Value!
                == EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse
        );
        Assert.Equal(NpgsqlDbType.Numeric, GetParam(activeFermenter, "capacity_ml").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.Integer, GetParam(activeFermenter, "watts").NpgsqlDbType);
        Assert.Equal(DBNull.Value, GetParam(activeFermenter, "watts").Value);
        Assert.Equal(DBNull.Value, GetParam(activeFermenter, "ended_at").Value);
        Assert.Equal(DBNull.Value, GetParam(activeFermenter, "end_event_id").Value);
        Assert.Equal(NpgsqlDbType.Uuid, GetParam(activeFermenter, "plan_revision_id").NpgsqlDbType);

        // Verify reservation_event parameter types
        var fulfilledEvent = Assert.Single(
            commands.Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.reservation_event (",
                    StringComparison.Ordinal
                )
            ),
            c =>
                (Guid)GetParam(c, "id").Value!
                == EquipmentResourcesFixtureIds.OwnerAFulfilledReservationEvent
        );
        Assert.Equal(NpgsqlDbType.Numeric, GetParam(fulfilledEvent, "reserved_delta").NpgsqlDbType);
        Assert.Equal(
            NpgsqlDbType.Numeric,
            GetParam(fulfilledEvent, "fulfilled_delta").NpgsqlDbType
        );
        Assert.Equal(NpgsqlDbType.Text, GetParam(fulfilledEvent, "reason").NpgsqlDbType);
        Assert.Equal(NpgsqlDbType.TimestampTz, GetParam(fulfilledEvent, "created_at").NpgsqlDbType);
    }

    private static NpgsqlParameter GetParam(NpgsqlBatchCommand command, string name) =>
        command.Parameters.Cast<NpgsqlParameter>().Single(p => p.ParameterName == name);
}
