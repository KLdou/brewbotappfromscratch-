using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Ordered untracked SELECT-only projections for equipment-resources-v1 tables.</summary>
public static class EquipmentResourcesFixtureQueries
{
    public static IQueryable<UserSettingsRow> UserSettings(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<UserSettingsRow>()
            .AsNoTracking()
            .OrderBy(row => row.Id)
            .Select(row => new UserSettingsRow
            {
                Id = row.Id,
                UserId = row.UserId,
                TimeZone = row.TimeZone,
                Language = row.Language,
                UnitSystem = row.UnitSystem,
                DensityUnit = row.DensityUnit,
                DensityMethod = row.DensityMethod,
                DefaultDensityDeviceId = row.DefaultDensityDeviceId,
                RemindersEnabled = row.RemindersEnabled,
                RepeatSeconds = row.RepeatSeconds,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
            });
    }

    public static IQueryable<BrewEquipmentUseRow> BrewEquipmentUses(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewEquipmentUseRow>()
            .AsNoTracking()
            .OrderBy(row => row.Id)
            .Select(row => new BrewEquipmentUseRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                BrewPlanId = row.BrewPlanId,
                PlanEquipmentId = row.PlanEquipmentId,
                EquipmentId = row.EquipmentId,
                Role = row.Role,
                NameSnapshot = row.NameSnapshot,
                CapacityMl = row.CapacityMl,
                Watts = row.Watts,
                StartedAt = row.StartedAt,
                EndedAt = row.EndedAt,
                EndEventId = row.EndEventId,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<ReservationEventRow> ReservationEvents(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<ReservationEventRow>()
            .AsNoTracking()
            .OrderBy(row => row.Id)
            .Select(row => new ReservationEventRow
            {
                Id = row.Id,
                UserId = row.UserId,
                ReservationId = row.ReservationId,
                OperationId = row.OperationId,
                ReservedDelta = row.ReservedDelta,
                FulfilledDelta = row.FulfilledDelta,
                Reason = row.Reason,
                CreatedAt = row.CreatedAt,
            });
    }
}
