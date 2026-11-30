using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesMaintenanceAclTests
{
    [Fact]
    public void New_acl_checks_are_scoped_to_resources_maintenance()
    {
        var legacy = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        var resources = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );

        Assert.True(resources.UsesResourceGrantChecks);
        Assert.False(legacy.UsesResourceGrantChecks);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void Exact_baseline_or_candidate_resource_grants_are_accepted(
        bool expectSelect,
        bool tableSelect,
        bool anyColumnSelect
    )
    {
        BrewPlanReadFixtureUpdater.ValidateResourceGrantInspection(
            "water_profile",
            expectSelect,
            tableSelect,
            anyColumnSelect,
            hasNonSelectPrivilege: false
        );
    }

    [Theory]
    [InlineData(false, true, true, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, false, true)]
    [InlineData(true, true, true, true)]
    public void Resource_grants_reject_partial_wrong_state_or_non_select_privileges(
        bool expectSelect,
        bool tableSelect,
        bool anyColumnSelect,
        bool hasNonSelectPrivilege
    )
    {
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanReadFixtureUpdater.ValidateResourceGrantInspection(
                "water_profile",
                expectSelect,
                tableSelect,
                anyColumnSelect,
                hasNonSelectPrivilege
            )
        );
    }
}
