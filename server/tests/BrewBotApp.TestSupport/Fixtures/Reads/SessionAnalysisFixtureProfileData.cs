using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class SessionAnalysisFixtureProfileData
{
    private const int expectedPredecessorTableCount = 33;

    private static readonly HashSet<string> expectedPredecessorTableNames = new(
        StringComparer.Ordinal
    )
    {
        "app_user",
        "beer_style",
        "brew_calculation",
        "brew_ingredient_usage",
        "brew_measurement",
        "brew_measurement_selection",
        "brew_plan",
        "brew_plan_equipment",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_plan_water",
        "brew_plan_water_addition",
        "brew_session",
        "brew_session_step",
        "brew_usage_revision",
        "calculation_measurement_input",
        "calculation_usage_input",
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "inventory_item",
        "inventory_reservation",
        "inventory_transaction",
        "measurement_correction",
        "measurement_device",
        "measurement_revision",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "water_profile",
    };

    private static readonly HashSet<string> updatedOwnerATableNames = new(StringComparer.Ordinal)
    {
        "domain_operation",
        "brew_ingredient_usage",
        "brew_usage_revision",
    };

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var baseTables = ActualResultFixtureProfileData
            .ComputeTableManifests()
            .Where(t => !updatedOwnerATableNames.Contains(t.TableName));

        var ownerAUpdatedTables = new[]
        {
            ActualResultFixtureProfileData.ComputeManifest(
                "domain_operation",
                [
                    .. ReadFixtureData.CreateOperations(),
                    .. BrewSessionDetailFixtureData.CreateOperations(),
                    .. BrewMeasurementFixtureData.CreateOperations(),
                    .. InventoryHistoryFixtureData.CreateOperations(),
                    .. ActualResultFixtureData.CreateOperations(),
                    .. SessionAnalysisFixtureData.CreateOperations(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeOperation
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "brew_ingredient_usage",
                [
                    .. BrewSessionDetailFixtureData.CreateUsages(),
                    .. ActualResultFixtureData.CreateUsages(),
                    .. SessionAnalysisFixtureData.CreateUsages(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeUsage
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "brew_usage_revision",
                [
                    .. BrewSessionDetailFixtureData.CreateRevisions(),
                    .. ActualResultFixtureData.CreateUsageRevisions(),
                    .. SessionAnalysisFixtureData.CreateUsageRevisions(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeRevision
            ),
        };

        var predecessor = baseTables
            .Concat(ownerAUpdatedTables)
            .OrderBy(t => t.TableName, StringComparer.Ordinal)
            .ToArray();

        var refs = SessionAnalysisFixtureData.CreateIngredientReferences();
        var events = SessionAnalysisFixtureData.CreateBrewEvents();
        var ledger = SessionAnalysisFixtureData.CreateUsageLedgerAllocations();
        try
        {
            return Compose(predecessor, refs, events, ledger);
        }
        finally
        {
            foreach (var ev in events)
            {
                ev.Metadata?.Dispose();
            }
        }
    }

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<IngredientReferenceRow> ingredientReferences,
        IEnumerable<BrewEventRow> brewEvents,
        IEnumerable<UsageLedgerAllocationRow> usageLedgerAllocations
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(ingredientReferences);
        ArgumentNullException.ThrowIfNull(brewEvents);
        ArgumentNullException.ThrowIfNull(usageLedgerAllocations);

        ValidatePredecessor(predecessor);

        var addedTables = new[]
        {
            ActualResultFixtureProfileData.ComputeManifest(
                "ingredient_reference",
                ingredientReferences,
                SessionAnalysisFixtureEncoder.EncodeIngredientReference
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "brew_event",
                brewEvents,
                SessionAnalysisFixtureEncoder.EncodeBrewEvent
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "usage_ledger_allocation",
                usageLedgerAllocations,
                SessionAnalysisFixtureEncoder.EncodeUsageLedgerAllocation
            ),
        };

        return predecessor
            .Concat(addedTables)
            .OrderBy(t => t.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    private static void ValidatePredecessor(IReadOnlyList<ReadTableManifest> predecessor)
    {
        if (predecessor.Count != expectedPredecessorTableCount)
        {
            throw new ArgumentException(
                $"Predecessor manifest must contain exactly {expectedPredecessorTableCount} tables.",
                nameof(predecessor)
            );
        }

        var tableNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in predecessor)
        {
            if (table is null || string.IsNullOrWhiteSpace(table.TableName))
            {
                throw new ArgumentException(
                    "Predecessor manifest entries must have non-empty table names.",
                    nameof(predecessor)
                );
            }

            if (!tableNames.Add(table.TableName))
            {
                throw new ArgumentException(
                    $"Predecessor manifest contains duplicate table '{table.TableName}'.",
                    nameof(predecessor)
                );
            }

            if (!expectedPredecessorTableNames.Contains(table.TableName))
            {
                throw new ArgumentException(
                    $"Predecessor manifest contains unexpected table '{table.TableName}'.",
                    nameof(predecessor)
                );
            }
        }

        if (!tableNames.SetEquals(expectedPredecessorTableNames))
        {
            throw new ArgumentException(
                "Predecessor manifest does not match the exact set of 33 required predecessor tables.",
                nameof(predecessor)
            );
        }
    }
}
