using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentResourcesFixtureProfileDataTests
{
    [Fact]
    public void Synthetic_facts_are_fk_consistent_and_cover_settings_occupancy_matching_and_reservation_events()
    {
        var users = ReadFixtureData.CreateUsers().Select(u => u.Id).ToHashSet();
        var devices = ReadFixtureData
            .CreateMeasurementDevices()
            .Select(d => (d.UserId, d.Id))
            .ToHashSet();
        var equipment = ReadFixtureData.CreateEquipment().ToDictionary(e => (e.UserId, e.Id));
        var sessions = BrewPlanReadFixtureData
            .CreateBrewSessions()
            .ToDictionary(s => (s.UserId, s.BrewPlanId, s.PlanRevisionId, s.Id));
        var planEquipment = BrewPlanResourcesFixtureData
            .CreateEquipment()
            .Select(e => (e.UserId, e.BrewPlanId, e.PlanRevisionId, e.Id))
            .ToHashSet();
        var events = SessionAnalysisFixtureData
            .CreateBrewEvents()
            .Select(e => (e.UserId, e.BrewSessionId, e.Id))
            .ToHashSet();
        var reservations = ReadFixtureData
            .CreateReservations()
            .Select(r => (r.UserId, r.Id))
            .ToHashSet();
        var operations = ReadFixtureData
            .CreateOperations()
            .Select(o => (o.UserId, o.Id))
            .ToHashSet();

        // user_settings: both OwnerA and OwnerB, distinct settings & default devices
        var userSettings = EquipmentResourcesFixtureData.CreateUserSettings();
        Assert.Equal(2, userSettings.Count);
        Assert.Equal(2, userSettings.Select(s => s.UserId).Distinct().Count());
        foreach (var s in userSettings)
        {
            Assert.Contains(s.UserId, users);
            Assert.False(string.IsNullOrWhiteSpace(s.TimeZone));
            Assert.Contains(s.UnitSystem, new[] { "Metric", "Imperial" });
            Assert.Contains(s.DensityUnit, new[] { "Brix", "SG" });
            Assert.Contains(s.DensityMethod, new[] { "Hydrometer", "Refractometer" });
            Assert.True(s.RepeatSeconds >= 1);
            Assert.True(s.ConcurrencyVersion >= 1);
            Assert.NotNull(s.DefaultDensityDeviceId);
            Assert.Contains((s.UserId, s.DefaultDensityDeviceId!.Value), devices);
        }

        // brew_equipment_use: active + released uses, occupied + free candidates
        var uses = EquipmentResourcesFixtureData.CreateBrewEquipmentUses();
        Assert.Equal(3, uses.Count);
        var activeUses = uses.Where(u => u.EndedAt is null).ToArray();
        var releasedUses = uses.Where(u => u.EndedAt is not null).ToArray();
        Assert.Equal(2, activeUses.Length);
        Assert.Single(releasedUses);

        foreach (var u in uses)
        {
            Assert.Contains(u.UserId, users);
            Assert.True(equipment.ContainsKey((u.UserId, u.EquipmentId)));
            Assert.True(
                sessions.ContainsKey((u.UserId, u.BrewPlanId, u.PlanRevisionId, u.BrewSessionId))
            );
            if (u.PlanEquipmentId.HasValue)
            {
                Assert.Contains(
                    (u.UserId, u.BrewPlanId, u.PlanRevisionId, u.PlanEquipmentId.Value),
                    planEquipment
                );
            }
            Assert.False(string.IsNullOrWhiteSpace(u.Role));
            Assert.False(string.IsNullOrWhiteSpace(u.NameSnapshot));
            Assert.True(u.CapacityMl is null or >= 0m);
            Assert.True(u.Watts is null or >= 1);
            Assert.True(u.ConcurrencyVersion >= 1);
            Assert.Equal(u.EndedAt is null, u.EndEventId is null);
            if (u.EndedAt.HasValue)
            {
                Assert.True(u.EndedAt.Value >= u.StartedAt);
                Assert.Contains((u.UserId, u.BrewSessionId, u.EndEventId!.Value), events);
            }
        }

        // OwnerA has both occupied kettle (KettleA) and free kettle (KettleUnknown)
        var occupiedEquipmentIds = activeUses.Select(u => u.EquipmentId).ToHashSet();
        Assert.Contains(ReadFixtureIds.OwnerAEquipmentKettleA, occupiedEquipmentIds);
        Assert.Contains(ReadFixtureIds.OwnerAEquipmentFermenter, occupiedEquipmentIds);
        Assert.DoesNotContain(ReadFixtureIds.OwnerAEquipmentKettleUnknown, occupiedEquipmentIds);

        // reservation_event: linked to existing reservations and operations across OwnerA and OwnerB
        var resEvents = EquipmentResourcesFixtureData.CreateReservationEvents();
        Assert.Equal(3, resEvents.Count);
        Assert.Contains(resEvents, e => e.UserId == ReadFixtureIds.OwnerA);
        Assert.Contains(resEvents, e => e.UserId == ReadFixtureIds.OwnerB);
        foreach (var e in resEvents)
        {
            Assert.Contains(e.UserId, users);
            Assert.Contains((e.UserId, e.ReservationId), reservations);
            Assert.Contains((e.UserId, e.OperationId), operations);
            Assert.False(string.IsNullOrWhiteSpace(e.Reason));
        }
    }

    [Fact]
    public void Encoders_are_sensitive_to_mutations_and_normalize_decimals()
    {
        var baseSettings = EquipmentResourcesFixtureData.CreateUserSettings()[0];
        var baseSettingsEncoded = EquipmentResourcesFixtureEncoder.EncodeUserSettings(baseSettings);
        var mutatedSettings = CloneSettings(baseSettings);
        mutatedSettings.RepeatSeconds += 1;
        Assert.NotEqual(
            baseSettingsEncoded,
            EquipmentResourcesFixtureEncoder.EncodeUserSettings(mutatedSettings)
        );

        var baseUse = EquipmentResourcesFixtureData.CreateBrewEquipmentUses()[0];
        var baseUseEncoded = EquipmentResourcesFixtureEncoder.EncodeBrewEquipmentUse(baseUse);
        var equivalentDecimalUse = CloneUse(baseUse);
        equivalentDecimalUse.CapacityMl = 30000.50m;
        Assert.Equal(
            baseUseEncoded,
            EquipmentResourcesFixtureEncoder.EncodeBrewEquipmentUse(equivalentDecimalUse)
        );
        var mutatedUse = CloneUse(baseUse);
        mutatedUse.Role = "Mash";
        Assert.NotEqual(
            baseUseEncoded,
            EquipmentResourcesFixtureEncoder.EncodeBrewEquipmentUse(mutatedUse)
        );

        var baseEvent = EquipmentResourcesFixtureData.CreateReservationEvents()[0];
        var baseEventEncoded = EquipmentResourcesFixtureEncoder.EncodeReservationEvent(baseEvent);
        var equivalentZeroEvent = CloneReservationEvent(baseEvent);
        equivalentZeroEvent.FulfilledDelta = 0.0m;
        Assert.Equal(
            baseEventEncoded,
            EquipmentResourcesFixtureEncoder.EncodeReservationEvent(equivalentZeroEvent)
        );
        var mutatedEvent = CloneReservationEvent(baseEvent);
        mutatedEvent.Reason = "Changed reason";
        Assert.NotEqual(
            baseEventEncoded,
            EquipmentResourcesFixtureEncoder.EncodeReservationEvent(mutatedEvent)
        );

        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureEncoder.EncodeUserSettings(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureEncoder.EncodeBrewEquipmentUse(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureEncoder.EncodeReservationEvent(null!)
        );
    }

    [Fact]
    public void Compose_rejects_invalid_predecessor_sets_and_null_inputs()
    {
        var predecessor = SessionAnalysisFixtureProfileData.ComputeTableManifests();
        var settings = EquipmentResourcesFixtureData.CreateUserSettings();
        var uses = EquipmentResourcesFixtureData.CreateBrewEquipmentUses();
        var events = EquipmentResourcesFixtureData.CreateReservationEvents();

        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(null!, settings, uses, events)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(predecessor, null!, uses, events)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(predecessor, settings, null!, events)
        );
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(predecessor, settings, uses, null!)
        );

        // Wrong count (35 instead of 36)
        Assert.Throws<ArgumentException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(
                predecessor.Take(35).ToArray(),
                settings,
                uses,
                events
            )
        );

        // Duplicate table
        var withDuplicate = predecessor.Take(35).Append(predecessor[0]).ToArray();
        Assert.Throws<ArgumentException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(withDuplicate, settings, uses, events)
        );

        // Unexpected table
        var withUnexpected = predecessor
            .Take(35)
            .Append(new ReadTableManifest("unexpected_table", 0, new string('0', 64)))
            .ToArray();
        Assert.Throws<ArgumentException>(() =>
            EquipmentResourcesFixtureProfileData.Compose(withUnexpected, settings, uses, events)
        );
    }

    private static UserSettingsRow CloneSettings(UserSettingsRow s) =>
        new()
        {
            Id = s.Id,
            UserId = s.UserId,
            TimeZone = s.TimeZone,
            Language = s.Language,
            UnitSystem = s.UnitSystem,
            DensityUnit = s.DensityUnit,
            DensityMethod = s.DensityMethod,
            DefaultDensityDeviceId = s.DefaultDensityDeviceId,
            RemindersEnabled = s.RemindersEnabled,
            RepeatSeconds = s.RepeatSeconds,
            CreatedAt = s.CreatedAt,
            UpdatedAt = s.UpdatedAt,
            ConcurrencyVersion = s.ConcurrencyVersion,
        };

    private static BrewEquipmentUseRow CloneUse(BrewEquipmentUseRow u) =>
        new()
        {
            Id = u.Id,
            UserId = u.UserId,
            BrewSessionId = u.BrewSessionId,
            BrewPlanId = u.BrewPlanId,
            PlanEquipmentId = u.PlanEquipmentId,
            EquipmentId = u.EquipmentId,
            Role = u.Role,
            NameSnapshot = u.NameSnapshot,
            CapacityMl = u.CapacityMl,
            Watts = u.Watts,
            StartedAt = u.StartedAt,
            EndedAt = u.EndedAt,
            EndEventId = u.EndEventId,
            CreatedAt = u.CreatedAt,
            UpdatedAt = u.UpdatedAt,
            ConcurrencyVersion = u.ConcurrencyVersion,
            PlanRevisionId = u.PlanRevisionId,
        };

    private static ReservationEventRow CloneReservationEvent(ReservationEventRow e) =>
        new()
        {
            Id = e.Id,
            UserId = e.UserId,
            ReservationId = e.ReservationId,
            OperationId = e.OperationId,
            ReservedDelta = e.ReservedDelta,
            FulfilledDelta = e.FulfilledDelta,
            Reason = e.Reason,
            CreatedAt = e.CreatedAt,
        };
}
