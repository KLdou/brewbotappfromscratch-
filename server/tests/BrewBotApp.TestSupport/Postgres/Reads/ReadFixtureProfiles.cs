using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Closed composition entry point for persistent GET fixture profiles.</summary>
public static class ReadFixtureProfiles
{
    public const string BaselineId = "baseline-v1";
    public const string BrewPlanId = "brew-plan-v1";
    public const string BrewPlanResourcesId = "brew-plan-resources-v1";
    public const string BrewSessionDetailId = "brew-session-detail-v1";
    public const string BrewMeasurementId = "brew-measurement-v1";
    public const string InventoryHistoryId = "inventory-history-v1";
    public const string ActualResultsId = "actual-results-v1";
    public const string SessionAnalysisId = "session-analysis-v1";
    public const string EquipmentResourcesId = "equipment-resources-v1";

    public static IReadFixtureProfile Resolve(string? id = null)
    {
        var selected = id ?? BaselineId;
        if (string.Equals(selected, BaselineId, StringComparison.Ordinal))
        {
            return new BaselineReadFixtureProfile();
        }
        if (string.Equals(selected, BrewPlanId, StringComparison.Ordinal))
        {
            return new BrewPlanReadFixtureProfile();
        }
        if (string.Equals(selected, BrewPlanResourcesId, StringComparison.Ordinal))
        {
            return new BrewPlanResourcesReadFixtureProfile();
        }
        if (string.Equals(selected, BrewSessionDetailId, StringComparison.Ordinal))
        {
            return new BrewSessionDetailReadFixtureProfile();
        }
        if (string.Equals(selected, BrewMeasurementId, StringComparison.Ordinal))
        {
            return new BrewMeasurementReadFixtureProfile();
        }
        if (string.Equals(selected, InventoryHistoryId, StringComparison.Ordinal))
        {
            return new InventoryHistoryReadFixtureProfile();
        }
        if (string.Equals(selected, ActualResultsId, StringComparison.Ordinal))
        {
            return new ActualResultReadFixtureProfile();
        }
        if (string.Equals(selected, SessionAnalysisId, StringComparison.Ordinal))
        {
            return new SessionAnalysisReadFixtureProfile();
        }
        if (string.Equals(selected, EquipmentResourcesId, StringComparison.Ordinal))
        {
            return new EquipmentResourcesReadFixtureProfile();
        }
        throw new InvalidOperationException("The requested read fixture profile is unsupported.");
    }

    public static ReadDatabaseManifest GenerateExpectedManifest(string? id = null) =>
        Resolve(id) switch
        {
            BaselineReadFixtureProfile => ReadFixtureData.BuildExpectedManifest(
                ReadDatabaseManifest.LoadDefault().SchemaSha256,
                ReadDatabaseManifest.LoadDefault().Migrations
            ),
            BrewPlanReadFixtureProfile profile => profile.GenerateCurrentExpectedManifest(),
            BrewPlanResourcesReadFixtureProfile profile =>
                profile.GenerateCurrentExpectedManifest(),
            BrewSessionDetailReadFixtureProfile profile =>
                profile.GenerateCurrentExpectedManifest(),
            BrewMeasurementReadFixtureProfile profile => profile.GenerateCurrentExpectedManifest(),
            InventoryHistoryReadFixtureProfile profile => profile.GenerateCurrentExpectedManifest(),
            ActualResultReadFixtureProfile profile => profile.GenerateCurrentExpectedManifest(),
            SessionAnalysisReadFixtureProfile profile => profile.GenerateCurrentExpectedManifest(),
            EquipmentResourcesReadFixtureProfile profile =>
                profile.GenerateCurrentExpectedManifest(),
            _ => throw new InvalidOperationException(
                "The requested read fixture profile is unsupported."
            ),
        };

    public static string GetManifestFileName(string? id = null) =>
        Resolve(id) switch
        {
            BrewPlanReadFixtureProfile => "brew-plan-fixtures.manifest.json",
            BrewPlanResourcesReadFixtureProfile => "brew-plan-resources-fixtures.manifest.json",
            BrewSessionDetailReadFixtureProfile => "brew-session-detail-fixtures.manifest.json",
            BrewMeasurementReadFixtureProfile => "brew-measurement-fixtures.manifest.json",
            InventoryHistoryReadFixtureProfile => "inventory-history-fixtures.manifest.json",
            ActualResultReadFixtureProfile => "actual-results-fixtures.manifest.json",
            SessionAnalysisReadFixtureProfile => "session-analysis-fixtures.manifest.json",
            EquipmentResourcesReadFixtureProfile => "equipment-resources-fixtures.manifest.json",
            _ => "read-fixtures.manifest.json",
        };
}
