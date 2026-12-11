using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewPlanReservationReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "plans.coverage")]
    public async Task GetPlanCoverageAsync_reads_planned_and_draft_coverage_from_live_postgresql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanReservationQueries>();

        // OwnerABrewPlan has 5 ingredients with active & fulfilled reservations in ReadFixtureData
        var plannedResult = await queries.GetPlanCoverageAsync(
            new BrewPlanCoverageQuery(ReadFixtureIds.OwnerABrewPlan)
        );
        Assert.True(plannedResult.IsSuccess, $"Unexpected error: {plannedResult.Error}");
        var cov = Assert.IsType<BrewPlanCoverage>(plannedResult.Value);
        Assert.Equal(ReadFixtureIds.OwnerABrewPlan, cov.BrewPlanId);
        Assert.Equal("Planned", cov.PlanStatus);
        Assert.Equal(5, cov.Lines.Count);

        var maltLine = Assert.Single(
            cov.Lines,
            l => l.PlanIngredientId == ReadFixtureIds.OwnerAPlanIngredientMalt
        );
        Assert.Equal(5000m, maltLine.RequiredAmount);
        Assert.Equal(1000m, maltLine.ReservedByThisPlanAmount);
        Assert.Equal(4000m, maltLine.ShortfallAmount);
        Assert.Equal("PartialShortfall", maltLine.CoverageStatus);

        var sufficientLine = Assert.Single(
            cov.Lines,
            l => l.PlanIngredientId == ReadFixtureIds.OwnerAPlanIngredientExpired
        );
        Assert.Equal(500m, sufficientLine.RequiredAmount);
        Assert.Equal(500m, sufficientLine.ReservedByThisPlanAmount);
        Assert.Equal(0m, sufficientLine.ShortfallAmount);
        Assert.Equal("Sufficient", sufficientLine.CoverageStatus);

        var fulfilledLine = Assert.Single(
            cov.Lines,
            l => l.PlanIngredientId == ReadFixtureIds.OwnerAPlanIngredientFulfilled
        );
        Assert.Equal(200m, fulfilledLine.FulfilledByThisPlanAmount);
        Assert.Equal("Fulfilled", fulfilledLine.CoverageStatus);

        var plannedKindLine = Assert.Single(
            cov.Lines,
            l => l.PlanIngredientId == ReadFixtureIds.OwnerAPlanIngredientPlannedKind
        );
        Assert.Equal(40m, plannedKindLine.ShortfallAmount);

        // Draft Plan1 from BrewPlanReadFixtureData
        var draftResult = await queries.GetPlanCoverageAsync(new BrewPlanCoverageQuery(P(1)));
        Assert.True(draftResult.IsSuccess, $"Unexpected error: {draftResult.Error}");
        Assert.Equal("Draft", draftResult.Value!.PlanStatus);
        Assert.All(draftResult.Value.Lines, l => Assert.Equal(0m, l.ReservedByThisPlanAmount));

        // Cross-owner plan returns NotFound
        var foreignResult = await queries.GetPlanCoverageAsync(
            new BrewPlanCoverageQuery(ReadFixtureIds.OwnerBBrewPlan)
        );
        Assert.False(foreignResult.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignResult.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "plans.reservations")]
    public async Task GetPlanReservationsAsync_reads_plan_reservations_and_enforces_ownership()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanReservationQueries>();

        var activeOnly = await queries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerABrewPlan,
                IncludeInactive: false,
                IncludeArchivedPlan: false,
                IncludeEvents: false
            )
        );
        Assert.True(activeOnly.IsSuccess, $"Unexpected error: {activeOnly.Error}");
        Assert.Equal(4, activeOnly.Value!.Items.Count);
        Assert.All(activeOnly.Value.Items, r => Assert.Equal("Active", r.Status));
        Assert.All(activeOnly.Value.Items, r => Assert.Empty(r.Events));

        var allIncludingFulfilled = await queries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(
                ReadFixtureIds.OwnerABrewPlan,
                IncludeInactive: true,
                IncludeArchivedPlan: false,
                IncludeEvents: false
            )
        );
        Assert.True(allIncludingFulfilled.IsSuccess);
        Assert.Equal(5, allIncludingFulfilled.Value!.Items.Count);
        Assert.Contains(
            allIncludingFulfilled.Value.Items,
            r =>
                r.ReservationId == ReadFixtureIds.OwnerAFulfilledReservation
                && r.Status == "Fulfilled"
        );

        // Cross-owner plan returns NotFound
        var foreignResult = await queries.GetPlanReservationsAsync(
            new BrewPlanReservationsQuery(ReadFixtureIds.OwnerBBrewPlan)
        );
        Assert.False(foreignResult.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignResult.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }
}
