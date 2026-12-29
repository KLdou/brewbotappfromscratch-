using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class EquipmentResourcesFixtureData
{
    private static readonly DateTimeOffset settingsBaseTime = new(
        2026,
        10,
        11,
        12,
        0,
        0,
        TimeSpan.Zero
    );

    private static readonly DateTimeOffset sessionBaseTime = new(
        2026,
        10,
        13,
        9,
        0,
        0,
        TimeSpan.Zero
    );

    private static readonly DateTimeOffset reservationBaseTime = new(
        2026,
        10,
        11,
        12,
        5,
        0,
        TimeSpan.Zero
    );

    public static IReadOnlyList<UserSettingsRow> CreateUserSettings() =>
        [
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAUserSettings,
                UserId = ReadFixtureIds.OwnerA,
                TimeZone = "Europe/Minsk",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "Brix",
                DensityMethod = "Refractometer",
                DefaultDensityDeviceId = ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = settingsBaseTime,
                UpdatedAt = settingsBaseTime,
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerBUserSettings,
                UserId = ReadFixtureIds.OwnerB,
                TimeZone = "UTC",
                Language = "en",
                UnitSystem = "Imperial",
                DensityUnit = "SG",
                DensityMethod = "Hydrometer",
                DefaultDensityDeviceId = ReadFixtureIds.OwnerBEquipmentDeviceMeter,
                RemindersEnabled = false,
                RepeatSeconds = 600,
                CreatedAt = settingsBaseTime,
                UpdatedAt = settingsBaseTime,
                ConcurrencyVersion = 1L,
            },
        ];

    public static IReadOnlyList<BrewEquipmentUseRow> CreateBrewEquipmentUses() =>
        [
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAActiveKettleUse,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                PlanEquipmentId = null,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Role = "Boil",
                NameSnapshot = "Owner A Kettle A",
                CapacityMl = 30000.500000m,
                Watts = 2500,
                StartedAt = sessionBaseTime.AddMinutes(10),
                EndedAt = null,
                EndEventId = null,
                CreatedAt = sessionBaseTime.AddMinutes(10),
                UpdatedAt = sessionBaseTime.AddMinutes(10),
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session2,
                BrewPlanId = BrewPlanFixtureIds.Plan4,
                PlanRevisionId = BrewPlanFixtureIds.Revision6,
                PlanEquipmentId = null,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentFermenter,
                Role = "Ferment",
                NameSnapshot = "Owner A Fermenter",
                CapacityMl = 40000.000000m,
                Watts = null,
                StartedAt = sessionBaseTime.AddMinutes(20),
                EndedAt = null,
                EndEventId = null,
                CreatedAt = sessionBaseTime.AddMinutes(20),
                UpdatedAt = sessionBaseTime.AddMinutes(20),
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAReleasedKettleUse,
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                PlanEquipmentId = BrewPlanResourcesFixtureIds.Equipment5,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentArchivedKettle,
                Role = "Boil",
                NameSnapshot = "Saved archived-source kettle",
                CapacityMl = 25000.000000m,
                Watts = 2000,
                StartedAt = sessionBaseTime.AddMinutes(6),
                EndedAt = sessionBaseTime.AddMinutes(12),
                EndEventId = SessionAnalysisFixtureIds.EventLegacyCorrection,
                CreatedAt = sessionBaseTime.AddMinutes(6),
                UpdatedAt = sessionBaseTime.AddMinutes(12),
                ConcurrencyVersion = 2L,
            },
        ];

    public static IReadOnlyList<ReservationEventRow> CreateReservationEvents() =>
        [
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAReservationCreatedEvent,
                UserId = ReadFixtureIds.OwnerA,
                ReservationId = ReadFixtureIds.OwnerABoundActiveReservation,
                OperationId = ReadFixtureData.OwnerAOperationId,
                ReservedDelta = 1000.000000m,
                FulfilledDelta = 0.000000m,
                Reason = "Initial bound reservation",
                CreatedAt = reservationBaseTime,
            },
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerAFulfilledReservationEvent,
                UserId = ReadFixtureIds.OwnerA,
                ReservationId = ReadFixtureIds.OwnerAFulfilledReservation,
                OperationId = ReadFixtureData.OwnerAOperationId,
                ReservedDelta = -500.000000m,
                FulfilledDelta = 500.000000m,
                Reason = "Fulfilled during brew session",
                CreatedAt = reservationBaseTime.AddMinutes(1),
            },
            new()
            {
                Id = EquipmentResourcesFixtureIds.OwnerBReservationCreatedEvent,
                UserId = ReadFixtureIds.OwnerB,
                ReservationId = ReadFixtureIds.OwnerBReservation,
                OperationId = ReadFixtureData.OwnerBOperationId,
                ReservedDelta = 1500.000000m,
                FulfilledDelta = 0.000000m,
                Reason = "Owner B initial reservation",
                CreatedAt = reservationBaseTime.AddMinutes(2),
            },
        ];
}
