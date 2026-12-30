using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Account.Queries;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class EquipmentResourcesReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid missingActorId = Guid.Parse(
        "00000099-0000-0000-0000-000000000099"
    );

    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "account.profile")]
    public async Task GetProfileAsync_reads_both_actors_with_settings_default_devices_and_handles_missing_actor()
    {
        var ownerASession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var ownerAQueries = ownerASession.GetRequiredService<IAccountQueries>();
        var ownerAResult = await ownerAQueries.GetProfileAsync();

        Assert.True(ownerAResult.IsSuccess, $"Unexpected error: {ownerAResult.Error}");
        var ownerAProfile = Assert.IsType<AccountProfileDetails>(ownerAResult.Value);
        Assert.Equal(ReadFixtureIds.OwnerA, ownerAProfile.UserId);
        var ownerASettings = Assert.IsType<AccountSettingsDetails>(ownerAProfile.Settings);
        Assert.Equal(EquipmentResourcesFixtureIds.OwnerAUserSettings, ownerASettings.Id);
        Assert.Equal("Europe/Minsk", ownerASettings.TimeZone);
        Assert.Equal("ru", ownerASettings.Language);
        Assert.Equal("Metric", ownerASettings.UnitSystem);
        Assert.Equal("Brix", ownerASettings.DensityUnit);
        Assert.Equal("Refractometer", ownerASettings.DensityMethod);
        Assert.Equal(
            ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
            ownerASettings.DefaultDensityDeviceId
        );
        var ownerADevice = Assert.IsType<AccountDensityDeviceSummary>(
            ownerASettings.DefaultDensityDevice
        );
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceRefractometer, ownerADevice.DeviceId);
        Assert.False(ownerADevice.IsArchived);
        Assert.True(ownerASettings.RemindersEnabled);
        Assert.Equal(300, ownerASettings.RepeatSeconds);
        Assert.Equal(1L, ownerASettings.ConcurrencyVersion);

        ownerASession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerASession.Context.ChangeTracker.Entries());

        var ownerBSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var ownerBQueries = ownerBSession.GetRequiredService<IAccountQueries>();
        var ownerBResult = await ownerBQueries.GetProfileAsync();

        Assert.True(ownerBResult.IsSuccess, $"Unexpected error: {ownerBResult.Error}");
        var ownerBProfile = Assert.IsType<AccountProfileDetails>(ownerBResult.Value);
        Assert.Equal(ReadFixtureIds.OwnerB, ownerBProfile.UserId);
        var ownerBSettings = Assert.IsType<AccountSettingsDetails>(ownerBProfile.Settings);
        Assert.Equal(EquipmentResourcesFixtureIds.OwnerBUserSettings, ownerBSettings.Id);
        Assert.Equal("UTC", ownerBSettings.TimeZone);
        Assert.Equal("en", ownerBSettings.Language);
        Assert.Equal("Imperial", ownerBSettings.UnitSystem);
        Assert.Equal("SG", ownerBSettings.DensityUnit);
        Assert.Equal("Hydrometer", ownerBSettings.DensityMethod);
        Assert.Equal(
            ReadFixtureIds.OwnerBEquipmentDeviceMeter,
            ownerBSettings.DefaultDensityDeviceId
        );
        var ownerBDevice = Assert.IsType<AccountDensityDeviceSummary>(
            ownerBSettings.DefaultDensityDevice
        );
        Assert.Equal(ReadFixtureIds.OwnerBEquipmentDeviceMeter, ownerBDevice.DeviceId);
        Assert.False(ownerBDevice.IsArchived);
        Assert.False(ownerBSettings.RemindersEnabled);
        Assert.Equal(600, ownerBSettings.RepeatSeconds);
        Assert.Equal(1L, ownerBSettings.ConcurrencyVersion);

        ownerBSession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerBSession.Context.ChangeTracker.Entries());

        var missingSession = this.fixture.CreateSession(new TestActor(missingActorId));
        var missingQueries = missingSession.GetRequiredService<IAccountQueries>();
        var missingResult = await missingQueries.GetProfileAsync();

        Assert.False(missingResult.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missingResult.Error!.Kind);

        missingSession.Recorder.AssertZeroMutations();
        Assert.Empty(missingSession.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "equipment.occupancy")]
    public async Task ListOccupancyAsync_returns_active_uses_excludes_ended_supports_filters_paging_and_isolation()
    {
        var ownerASession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var ownerAQueries = ownerASession.GetRequiredService<IEquipmentOccupancyQueries>();

        var allActiveResult = await ownerAQueries.ListOccupancyAsync(new EquipmentOccupancyQuery());
        Assert.True(allActiveResult.IsSuccess, $"Unexpected error: {allActiveResult.Error}");
        var allActive = Assert.IsType<EquipmentOccupancyPage>(allActiveResult.Value);
        Assert.Equal(2, allActive.TotalRows);
        Assert.False(allActive.HasMore);
        Assert.Equal(2, allActive.Items.Count);
        Assert.Equal(
            new[]
            {
                EquipmentResourcesFixtureIds.OwnerAActiveKettleUse,
                EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse,
            },
            allActive.Items.Select(item => item.EquipmentUseId)
        );
        Assert.DoesNotContain(
            allActive.Items,
            item => item.EquipmentUseId == EquipmentResourcesFixtureIds.OwnerAReleasedKettleUse
        );

        var kettleUse = Assert.Single(
            allActive.Items,
            item => item.EquipmentUseId == EquipmentResourcesFixtureIds.OwnerAActiveKettleUse
        );
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentKettleA, kettleUse.EquipmentId);
        Assert.Equal("Kettle", kettleUse.EquipmentKind);
        Assert.Equal("Boil", kettleUse.Role);
        Assert.Equal(BrewPlanFixtureIds.Session1, kettleUse.BrewSessionId);
        Assert.Equal(BrewPlanFixtureIds.Plan3, kettleUse.BrewPlanId);

        var fermenterUse = Assert.Single(
            allActive.Items,
            item => item.EquipmentUseId == EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse
        );
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentFermenter, fermenterUse.EquipmentId);
        Assert.Equal("Fermenter", fermenterUse.EquipmentKind);
        Assert.Equal("Ferment", fermenterUse.Role);
        Assert.Equal(BrewPlanFixtureIds.Session2, fermenterUse.BrewSessionId);
        Assert.Equal(BrewPlanFixtureIds.Plan4, fermenterUse.BrewPlanId);

        var kindFilteredResult = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(Kind: "Kettle")
        );
        Assert.True(kindFilteredResult.IsSuccess, $"Unexpected error: {kindFilteredResult.Error}");
        Assert.Equal(1, kindFilteredResult.Value!.TotalRows);
        Assert.False(kindFilteredResult.Value.HasMore);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAActiveKettleUse,
            Assert.Single(kindFilteredResult.Value.Items).EquipmentUseId
        );

        var equipmentFilteredResult = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(EquipmentId: ReadFixtureIds.OwnerAEquipmentFermenter)
        );
        Assert.True(
            equipmentFilteredResult.IsSuccess,
            $"Unexpected error: {equipmentFilteredResult.Error}"
        );
        Assert.Equal(1, equipmentFilteredResult.Value!.TotalRows);
        Assert.False(equipmentFilteredResult.Value.HasMore);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse,
            Assert.Single(equipmentFilteredResult.Value.Items).EquipmentUseId
        );

        var releasedEquipmentResult = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(EquipmentId: ReadFixtureIds.OwnerAEquipmentArchivedKettle)
        );
        Assert.True(
            releasedEquipmentResult.IsSuccess,
            $"Unexpected error: {releasedEquipmentResult.Error}"
        );
        Assert.Equal(0, releasedEquipmentResult.Value!.TotalRows);
        Assert.Empty(releasedEquipmentResult.Value.Items);

        var page0Result = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(Offset: 0, Limit: 1)
        );
        Assert.True(page0Result.IsSuccess, $"Unexpected error: {page0Result.Error}");
        Assert.Equal(2, page0Result.Value!.TotalRows);
        Assert.True(page0Result.Value.HasMore);
        var firstPagedItem = Assert.Single(page0Result.Value.Items);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAActiveKettleUse,
            firstPagedItem.EquipmentUseId
        );

        var page1Result = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(Offset: 1, Limit: 1)
        );
        Assert.True(page1Result.IsSuccess, $"Unexpected error: {page1Result.Error}");
        Assert.Equal(2, page1Result.Value!.TotalRows);
        Assert.False(page1Result.Value.HasMore);
        var secondPagedItem = Assert.Single(page1Result.Value.Items);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAActiveFermenterUse,
            secondPagedItem.EquipmentUseId
        );
        Assert.NotEqual(firstPagedItem.EquipmentUseId, secondPagedItem.EquipmentUseId);

        var beyondEndResult = await ownerAQueries.ListOccupancyAsync(
            new EquipmentOccupancyQuery(Offset: 2, Limit: 1)
        );
        Assert.True(beyondEndResult.IsSuccess, $"Unexpected error: {beyondEndResult.Error}");
        Assert.Equal(2, beyondEndResult.Value!.TotalRows);
        Assert.False(beyondEndResult.Value.HasMore);
        Assert.Empty(beyondEndResult.Value.Items);

        ownerASession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerASession.Context.ChangeTracker.Entries());

        var ownerBSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var ownerBQueries = ownerBSession.GetRequiredService<IEquipmentOccupancyQueries>();
        var ownerBResult = await ownerBQueries.ListOccupancyAsync(new EquipmentOccupancyQuery());
        Assert.True(ownerBResult.IsSuccess, $"Unexpected error: {ownerBResult.Error}");
        Assert.Equal(0, ownerBResult.Value!.TotalRows);
        Assert.False(ownerBResult.Value.HasMore);
        Assert.Empty(ownerBResult.Value.Items);

        ownerBSession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerBSession.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "equipment.matching")]
    public async Task MatchEquipmentAsync_distinguishes_occupied_and_free_validates_criteria_and_prevents_foreign_or_archived_leaks()
    {
        var ownerASession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var ownerAQueries = ownerASession.GetRequiredService<IEquipmentMatchingQueries>();

        var ownerAResult = await ownerAQueries.MatchEquipmentAsync(
            new EquipmentMatchQuery(
                Kind: "Kettle",
                PreBoilMl: 25000m,
                MinimumPowerWatts: 2000,
                IncludeUnserviceable: true
            )
        );
        Assert.True(ownerAResult.IsSuccess, $"Unexpected error: {ownerAResult.Error}");
        var matchResult = Assert.IsType<EquipmentMatchResult>(ownerAResult.Value);

        Assert.All(
            matchResult.Candidates,
            candidate =>
            {
                Assert.Equal("Kettle", candidate.Equipment.Kind);
                Assert.Null(candidate.Equipment.ArchivedAt);
            }
        );
        Assert.DoesNotContain(
            matchResult.Candidates,
            candidate =>
                candidate.Equipment.EquipmentId == ReadFixtureIds.OwnerAEquipmentArchivedKettle
        );

        var occupiedKettle = Assert.Single(
            matchResult.Candidates,
            candidate => candidate.Equipment.EquipmentId == ReadFixtureIds.OwnerAEquipmentKettleA
        );
        var activeOccupancy = Assert.Single(occupiedKettle.ActiveOccupancies);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAActiveKettleUse,
            activeOccupancy.EquipmentUseId
        );
        Assert.Equal(BrewPlanFixtureIds.Session1, activeOccupancy.BrewSessionId);

        var freeKettle = Assert.Single(
            matchResult.Candidates,
            candidate =>
                candidate.Equipment.EquipmentId == ReadFixtureIds.OwnerAEquipmentKettleUnknown
        );
        Assert.Empty(freeKettle.ActiveOccupancies);
        Assert.True(freeKettle.HasUnknownLimits);

        ownerASession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerASession.Context.ChangeTracker.Entries());

        var ownerBSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var ownerBQueries = ownerBSession.GetRequiredService<IEquipmentMatchingQueries>();
        var ownerBResult = await ownerBQueries.MatchEquipmentAsync(
            new EquipmentMatchQuery(PreBoilMl: 20000m, IncludeUnserviceable: true)
        );
        Assert.True(ownerBResult.IsSuccess, $"Unexpected error: {ownerBResult.Error}");
        Assert.All(
            ownerBResult.Value!.Candidates,
            candidate =>
            {
                Assert.Null(candidate.Equipment.ArchivedAt);
                Assert.NotEqual(
                    ReadFixtureIds.OwnerAEquipmentKettleA,
                    candidate.Equipment.EquipmentId
                );
                Assert.NotEqual(
                    ReadFixtureIds.OwnerAEquipmentKettleUnknown,
                    candidate.Equipment.EquipmentId
                );
                Assert.NotEqual(
                    ReadFixtureIds.OwnerAEquipmentFermenter,
                    candidate.Equipment.EquipmentId
                );
            }
        );

        ownerBSession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerBSession.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "plans.reservation_events")]
    public async Task GetPlanReservationsAsync_includes_exact_events_with_fulfilled_compares_false_and_enforces_owner_isolation()
    {
        var ownerASession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var ownerAQueries = ownerASession.GetRequiredService<IBrewPlanReservationQueries>();

        var withEventsResult = await ownerAQueries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerABrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: true
            )
        );
        Assert.True(withEventsResult.IsSuccess, $"Unexpected error: {withEventsResult.Error}");
        var withEvents = Assert.IsType<BrewPlanReservationsDetails>(withEventsResult.Value);
        Assert.Equal(5, withEvents.Items.Count);

        var boundActive = Assert.Single(
            withEvents.Items,
            item => item.ReservationId == ReadFixtureIds.OwnerABoundActiveReservation
        );
        var boundActiveEvent = Assert.Single(boundActive.Events);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAReservationCreatedEvent,
            boundActiveEvent.EventId
        );
        Assert.Equal(ReadFixtureData.OwnerAOperationId, boundActiveEvent.OperationId);
        Assert.Equal(1000m, boundActiveEvent.ReservedDelta);
        Assert.Equal(0m, boundActiveEvent.FulfilledDelta);
        Assert.Equal("Initial bound reservation", boundActiveEvent.Reason);

        var fulfilled = Assert.Single(
            withEvents.Items,
            item => item.ReservationId == ReadFixtureIds.OwnerAFulfilledReservation
        );
        Assert.Equal("Fulfilled", fulfilled.Status);
        var fulfilledEvent = Assert.Single(fulfilled.Events);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerAFulfilledReservationEvent,
            fulfilledEvent.EventId
        );
        Assert.Equal(ReadFixtureData.OwnerAOperationId, fulfilledEvent.OperationId);
        Assert.Equal(-500m, fulfilledEvent.ReservedDelta);
        Assert.Equal(500m, fulfilledEvent.FulfilledDelta);
        Assert.Equal("Fulfilled during brew session", fulfilledEvent.Reason);

        Assert.DoesNotContain(
            withEvents.Items.SelectMany(item => item.Events),
            ev => ev.EventId == EquipmentResourcesFixtureIds.OwnerBReservationCreatedEvent
        );

        var withoutEventsResult = await ownerAQueries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerABrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: false
            )
        );
        Assert.True(
            withoutEventsResult.IsSuccess,
            $"Unexpected error: {withoutEventsResult.Error}"
        );
        Assert.Equal(5, withoutEventsResult.Value!.Items.Count);
        Assert.All(withoutEventsResult.Value.Items, item => Assert.Empty(item.Events));

        var ownerAForeignResult = await ownerAQueries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerBBrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: true
            )
        );
        Assert.False(ownerAForeignResult.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, ownerAForeignResult.Error!.Kind);

        ownerASession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerASession.Context.ChangeTracker.Entries());

        var ownerBSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var ownerBQueries = ownerBSession.GetRequiredService<IBrewPlanReservationQueries>();

        var ownerBResult = await ownerBQueries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerBBrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: true
            )
        );
        Assert.True(ownerBResult.IsSuccess, $"Unexpected error: {ownerBResult.Error}");
        var ownerBReservation = Assert.Single(
            ownerBResult.Value!.Items,
            item => item.ReservationId == ReadFixtureIds.OwnerBReservation
        );
        var ownerBEvent = Assert.Single(ownerBReservation.Events);
        Assert.Equal(
            EquipmentResourcesFixtureIds.OwnerBReservationCreatedEvent,
            ownerBEvent.EventId
        );
        Assert.Equal(ReadFixtureData.OwnerBOperationId, ownerBEvent.OperationId);
        Assert.Equal(1500m, ownerBEvent.ReservedDelta);
        Assert.Equal(0m, ownerBEvent.FulfilledDelta);
        Assert.Equal("Owner B initial reservation", ownerBEvent.Reason);

        var ownerBForeignResult = await ownerBQueries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerABrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: true
            )
        );
        Assert.False(ownerBForeignResult.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, ownerBForeignResult.Error!.Kind);

        ownerBSession.Recorder.AssertZeroMutations();
        Assert.Empty(ownerBSession.Context.ChangeTracker.Entries());
    }
}
