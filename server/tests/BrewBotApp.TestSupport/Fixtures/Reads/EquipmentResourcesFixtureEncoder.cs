using System.Globalization;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class EquipmentResourcesFixtureEncoder
{
    public static string EncodeUserSettings(UserSettingsRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.TimeZone,
            row.Language,
            row.UnitSystem,
            row.DensityUnit,
            row.DensityMethod,
            row.DefaultDensityDeviceId,
            row.RemindersEnabled,
            row.RepeatSeconds,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );
    }

    public static string EncodeBrewEquipmentUse(BrewEquipmentUseRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.BrewPlanId,
            row.PlanEquipmentId,
            row.EquipmentId,
            row.Role,
            row.NameSnapshot,
            NormalizeDecimal(row.CapacityMl),
            row.Watts,
            row.StartedAt,
            row.EndedAt,
            row.EndEventId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.PlanRevisionId
        );
    }

    public static string EncodeReservationEvent(ReservationEventRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.ReservationId,
            row.OperationId,
            NormalizeDecimal(row.ReservedDelta),
            NormalizeDecimal(row.FulfilledDelta),
            row.Reason,
            row.CreatedAt
        );
    }

    private static string? NormalizeDecimal(decimal? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        return value.Value == 0m
            ? "0"
            : value.Value.ToString("0.############################", CultureInfo.InvariantCulture);
    }
}
