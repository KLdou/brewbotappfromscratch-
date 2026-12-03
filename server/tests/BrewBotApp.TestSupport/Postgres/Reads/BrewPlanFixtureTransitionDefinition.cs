namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Closed immutable definition of an authorized BrewPlan read-fixture transition.
/// </summary>
internal sealed class BrewPlanFixtureTransitionDefinition
{
    private const string resourcesCandidateHash =
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367";
    private const string sessionDetailCandidateHash =
        "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c";
    private const string measurementCandidateHash =
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a";
    private const string inventoryHistoryCandidateHash =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

    private BrewPlanFixtureTransitionDefinition(
        string baselineProfileId,
        string candidateProfileId,
        string baselineHash,
        string candidateHash,
        int commandCount,
        int baselineTableCount,
        int candidateTableCount,
        IReadOnlyList<string> additionalTableNames
    )
    {
        this.BaselineProfileId = baselineProfileId;
        this.CandidateProfileId = candidateProfileId;
        this.BaselineHash = baselineHash;
        this.CandidateHash = candidateHash;
        this.CommandCount = commandCount;
        this.BaselineTableCount = baselineTableCount;
        this.CandidateTableCount = candidateTableCount;
        this.AdditionalTableNames = additionalTableNames;
    }

    internal static BrewPlanFixtureTransitionDefinition Legacy { get; } =
        new(
            ReadFixtureProfiles.BaselineId,
            ReadFixtureProfiles.BrewPlanId,
            BrewPlanFixtureUpdateGuard.BaselineHash,
            BrewPlanFixtureUpdateGuard.CandidateHash,
            48,
            16,
            18,
            Array.AsReadOnly(["brew_plan_step", "brew_session"])
        );

    internal static BrewPlanFixtureTransitionDefinition Resources { get; } =
        new(
            ReadFixtureProfiles.BrewPlanId,
            ReadFixtureProfiles.BrewPlanResourcesId,
            BrewPlanFixtureUpdateGuard.CandidateHash,
            resourcesCandidateHash,
            28,
            18,
            22,
            Array.AsReadOnly([
                "brew_plan_equipment",
                "brew_plan_water",
                "brew_plan_water_addition",
                "water_profile",
            ])
        );

    internal static BrewPlanFixtureTransitionDefinition SessionDetail { get; } =
        new(
            ReadFixtureProfiles.BrewPlanResourcesId,
            ReadFixtureProfiles.BrewSessionDetailId,
            resourcesCandidateHash,
            sessionDetailCandidateHash,
            24,
            22,
            25,
            Array.AsReadOnly(["brew_ingredient_usage", "brew_session_step", "brew_usage_revision"])
        );

    internal static BrewPlanFixtureTransitionDefinition Measurement { get; } =
        new(
            ReadFixtureProfiles.BrewSessionDetailId,
            ReadFixtureProfiles.BrewMeasurementId,
            sessionDetailCandidateHash,
            measurementCandidateHash,
            51,
            25,
            29,
            Array.AsReadOnly([
                "brew_measurement",
                "brew_measurement_selection",
                "measurement_correction",
                "measurement_revision",
            ])
        );

    internal static BrewPlanFixtureTransitionDefinition InventoryHistory { get; } =
        new(
            ReadFixtureProfiles.BrewMeasurementId,
            ReadFixtureProfiles.InventoryHistoryId,
            measurementCandidateHash,
            inventoryHistoryCandidateHash,
            12,
            29,
            30,
            Array.AsReadOnly(["inventory_transaction"])
        );

    internal string BaselineProfileId { get; }
    internal string CandidateProfileId { get; }
    internal string BaselineHash { get; }
    internal string CandidateHash { get; }
    internal int CommandCount { get; }
    internal int BaselineTableCount { get; }
    internal int CandidateTableCount { get; }
    internal IReadOnlyList<string> AdditionalTableNames { get; }
}
