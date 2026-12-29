using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class EquipmentResourcesGetSeed
{
    private static readonly string[] targetMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public IReadOnlyList<string> GetExpectedMigrations() => targetMigrations;

    public void VerifyAssemblyMigrations(IEnumerable<string> assemblyMigrations)
    {
        ArgumentNullException.ThrowIfNull(assemblyMigrations);
        var actual = assemblyMigrations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var expected = targetMigrations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        if (
            !ReadProvisioningMigrationTarget.IsAllowedAssemblyChainForExpectedMigrations(
                actual,
                expected
            )
        )
        {
            throw new InvalidOperationException(
                "Assembly migrations do not match equipment-resources-v1 target migrations."
            );
        }
    }

    public NpgsqlBatch CreateEquipmentResourcesBatch()
    {
        var batch = new NpgsqlBatch { EnableErrorBarriers = false };

        var userSettings = EquipmentResourcesFixtureData.CreateUserSettings();
        var equipmentUses = EquipmentResourcesFixtureData.CreateBrewEquipmentUses();
        var reservationEvents = EquipmentResourcesFixtureData.CreateReservationEvents();

        foreach (var row in userSettings.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddUserSettings(batch, row);
        }

        foreach (var row in equipmentUses.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal))
        {
            AddBrewEquipmentUse(batch, row);
        }

        foreach (
            var row in reservationEvents.OrderBy(r => r.Id.ToString("D"), StringComparer.Ordinal)
        )
        {
            AddReservationEvent(batch, row);
        }

        return batch;
    }

    public async Task SeedAllAsync(
        BrewBotDbContext context,
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(adminConnection);
        cancellationToken.ThrowIfCancellationRequested();

        await new SessionAnalysisGetSeed().SeedAllAsync(
            context,
            adminConnection,
            cancellationToken
        );
        await using var batch = this.CreateEquipmentResourcesBatch();
        await using var transaction = await adminConnection.BeginTransactionAsync(
            cancellationToken
        );

        batch.Connection = adminConnection;
        batch.Transaction = transaction;
        batch.Timeout = 30;
        await batch.ExecuteNonQueryAsync(cancellationToken);

        var affectedPerCommand = new List<int>(batch.BatchCommands.Count);
        foreach (var command in batch.BatchCommands)
        {
            affectedPerCommand.Add(checked((int)command.RecordsAffected));
        }

        ActualResultGetSeed.ValidateAffectedRows(affectedPerCommand, batch.BatchCommands.Count);

        await using (
            var verifyConstraints = new NpgsqlCommand(
                "SET CONSTRAINTS ALL IMMEDIATE",
                adminConnection,
                transaction
            )
        )
        {
            await verifyConstraints.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static void AddUserSettings(NpgsqlBatch batch, UserSettingsRow row) =>
        AddInsert(
            batch,
            "user_settings",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("time_zone", row.TimeZone, NpgsqlDbType.Text),
            ("language", row.Language, NpgsqlDbType.Varchar),
            ("unit_system", row.UnitSystem, NpgsqlDbType.Varchar),
            ("density_unit", row.DensityUnit, NpgsqlDbType.Varchar),
            ("density_method", row.DensityMethod, NpgsqlDbType.Varchar),
            ("default_density_device_id", row.DefaultDensityDeviceId, NpgsqlDbType.Uuid),
            ("reminders_enabled", row.RemindersEnabled, NpgsqlDbType.Boolean),
            ("repeat_seconds", row.RepeatSeconds, NpgsqlDbType.Integer),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint)
        );

    private static void AddBrewEquipmentUse(NpgsqlBatch batch, BrewEquipmentUseRow row) =>
        AddInsert(
            batch,
            "brew_equipment_use",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("brew_session_id", row.BrewSessionId, NpgsqlDbType.Uuid),
            ("brew_plan_id", row.BrewPlanId, NpgsqlDbType.Uuid),
            ("plan_equipment_id", row.PlanEquipmentId, NpgsqlDbType.Uuid),
            ("equipment_id", row.EquipmentId, NpgsqlDbType.Uuid),
            ("role", row.Role, NpgsqlDbType.Text),
            ("name_snapshot", row.NameSnapshot, NpgsqlDbType.Text),
            ("capacity_ml", row.CapacityMl, NpgsqlDbType.Numeric),
            ("watts", row.Watts, NpgsqlDbType.Integer),
            ("started_at", row.StartedAt, NpgsqlDbType.TimestampTz),
            ("ended_at", row.EndedAt, NpgsqlDbType.TimestampTz),
            ("end_event_id", row.EndEventId, NpgsqlDbType.Uuid),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz),
            ("updated_at", row.UpdatedAt, NpgsqlDbType.TimestampTz),
            ("concurrency_version", row.ConcurrencyVersion, NpgsqlDbType.Bigint),
            ("plan_revision_id", row.PlanRevisionId, NpgsqlDbType.Uuid)
        );

    private static void AddReservationEvent(NpgsqlBatch batch, ReservationEventRow row) =>
        AddInsert(
            batch,
            "reservation_event",
            ("id", row.Id, NpgsqlDbType.Uuid),
            ("user_id", row.UserId, NpgsqlDbType.Uuid),
            ("reservation_id", row.ReservationId, NpgsqlDbType.Uuid),
            ("operation_id", row.OperationId, NpgsqlDbType.Uuid),
            ("reserved_delta", row.ReservedDelta, NpgsqlDbType.Numeric),
            ("fulfilled_delta", row.FulfilledDelta, NpgsqlDbType.Numeric),
            ("reason", row.Reason, NpgsqlDbType.Text),
            ("created_at", row.CreatedAt, NpgsqlDbType.TimestampTz)
        );

    private static void AddInsert(
        NpgsqlBatch batch,
        string tableName,
        params (string Column, object? Value, NpgsqlDbType Type)[] columns
    )
    {
        var columnList = string.Join(", ", columns.Select(c => c.Column));
        var paramList = string.Join(", ", columns.Select(c => "@" + c.Column));
        var command = new NpgsqlBatchCommand(
            $"INSERT INTO brew.{tableName} ({columnList}) VALUES ({paramList})"
        );
        foreach (var (column, value, type) in columns)
        {
            AddParameter(command, column, value, type);
        }

        batch.BatchCommands.Add(command);
    }

    private static void AddParameter(
        NpgsqlBatchCommand command,
        string name,
        object? value,
        NpgsqlDbType type
    )
    {
        var parameter = new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value };
        command.Parameters.Add(parameter);
    }
}
