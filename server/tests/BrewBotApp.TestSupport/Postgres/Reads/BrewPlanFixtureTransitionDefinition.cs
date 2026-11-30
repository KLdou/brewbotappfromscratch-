namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Closed immutable definition of an authorized BrewPlan read-fixture transition.
/// </summary>
internal sealed class BrewPlanFixtureTransitionDefinition
{
    private BrewPlanFixtureTransitionDefinition(
        string baselineProfileId,
        string candidateProfileId,
        string baselineHash,
        string candidateHash,
        int commandCount,
        IReadOnlyList<string> additionalTableNames
    )
    {
        this.BaselineProfileId = baselineProfileId;
        this.CandidateProfileId = candidateProfileId;
        this.BaselineHash = baselineHash;
        this.CandidateHash = candidateHash;
        this.CommandCount = commandCount;
        this.AdditionalTableNames = additionalTableNames;
    }

    internal static BrewPlanFixtureTransitionDefinition Legacy { get; } =
        new(
            ReadFixtureProfiles.BaselineId,
            ReadFixtureProfiles.BrewPlanId,
            BrewPlanFixtureUpdateGuard.BaselineHash,
            BrewPlanFixtureUpdateGuard.CandidateHash,
            48,
            Array.AsReadOnly(["brew_plan_step", "brew_session"])
        );

    internal static BrewPlanFixtureTransitionDefinition Resources { get; } =
        new(
            ReadFixtureProfiles.BrewPlanId,
            ReadFixtureProfiles.BrewPlanResourcesId,
            BrewPlanFixtureUpdateGuard.CandidateHash,
            "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367",
            28,
            Array.AsReadOnly([
                "brew_plan_equipment",
                "brew_plan_water",
                "brew_plan_water_addition",
                "water_profile",
            ])
        );

    internal string BaselineProfileId { get; }
    internal string CandidateProfileId { get; }
    internal string BaselineHash { get; }
    internal string CandidateHash { get; }
    internal int CommandCount { get; }
    internal IReadOnlyList<string> AdditionalTableNames { get; }
}
