using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSqlTranslationTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid measurementId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid deviceId = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static readonly Guid stepId = Guid.Parse("50000000-0000-0000-0000-000000000005");

    [Fact]
    public void Write_projection_queryables_translate_to_postgres_sql_without_client_evaluation()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var opSql = BrewMeasurementWriteRepository
            .BuildExistingOperationQueryable(db.Set<DomainOperationRow>(), ownerId, "k1")
            .ToQueryString();
        Assert.Contains("domain_operation", opSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", opSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("idempotency_key", opSql, StringComparison.OrdinalIgnoreCase);

        var settingsSql = BrewMeasurementWriteRepository
            .BuildOwnerSettingsQueryable(db.Set<UserSettingsRow>(), ownerId)
            .ToQueryString();
        Assert.Contains("user_settings", settingsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", settingsSql, StringComparison.OrdinalIgnoreCase);

        var deviceSql = BrewMeasurementWriteRepository
            .BuildOwnedDeviceQueryable(
                db.Set<MeasurementDeviceRow>(),
                db.Set<EquipmentRow>(),
                ownerId,
                deviceId
            )
            .ToQueryString();
        Assert.Contains("measurement_device", deviceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("equipment", deviceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", deviceSql, StringComparison.OrdinalIgnoreCase);

        var targetSelStatesSql = BrewMeasurementWriteRepository
            .BuildTargetSelectionStatesQueryable(
                db.Set<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                measurementId
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            targetSelStatesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "concurrency_version",
            targetSelStatesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("user_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);

        var roleSelStateSql = BrewMeasurementWriteRepository
            .BuildRoleSelectionStateQueryable(
                db.Set<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                "FG"
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            roleSelStateSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("concurrency_version", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role", roleSelStateSql, StringComparison.OrdinalIgnoreCase);

        var stepSql = BrewMeasurementWriteRepository
            .BuildOwnedStepExistsQueryable(db.Set<BrewSessionStepRow>(), ownerId, sessionId, stepId)
            .ToQueryString();
        Assert.Contains("brew_session_step", stepSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", stepSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", stepSql, StringComparison.OrdinalIgnoreCase);

        var msgSql = BrewMeasurementWriteRepository
            .BuildOwnedConfirmationMessageQueryable(
                db.Set<ConversationMessageRow>(),
                ownerId,
                stepId
            )
            .ToQueryString();
        Assert.Contains("conversation_message", msgSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", msgSql, StringComparison.OrdinalIgnoreCase);

        var batchSql = BrewMeasurementWriteRepository
            .BuildOwnedMeasurementCurrentRevisionBatchQueryable(
                db.Set<BrewMeasurementRow>(),
                db.Set<MeasurementRevisionRow>(),
                ownerId,
                sessionId,
                [measurementId]
            )
            .ToQueryString();
        Assert.Contains("brew_measurement", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_revision", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("current_revision_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wort_correction_factor", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notes", batchSql, StringComparison.OrdinalIgnoreCase);
    }
}
