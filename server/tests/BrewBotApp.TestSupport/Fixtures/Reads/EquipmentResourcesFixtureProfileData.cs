using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class EquipmentResourcesFixtureProfileData
{
    private const int expectedPredecessorTableCount = 36;

    private static readonly HashSet<string> expectedPredecessorTableNames = new(
        StringComparer.Ordinal
    )
    {
        "app_user",
        "beer_style",
        "brew_calculation",
        "brew_event",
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
        "ingredient_reference",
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
        "usage_ledger_allocation",
        "water_profile",
    };

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var predecessor = SessionAnalysisFixtureProfileData.ComputeTableManifests();
        var userSettings = EquipmentResourcesFixtureData.CreateUserSettings();
        var equipmentUses = EquipmentResourcesFixtureData.CreateBrewEquipmentUses();
        var reservationEvents = EquipmentResourcesFixtureData.CreateReservationEvents();
        return Compose(predecessor, userSettings, equipmentUses, reservationEvents);
    }

    public static IReadOnlyList<ReadTableManifest> Compose(
        IReadOnlyList<ReadTableManifest> predecessor,
        IEnumerable<UserSettingsRow> userSettings,
        IEnumerable<BrewEquipmentUseRow> brewEquipmentUses,
        IEnumerable<ReservationEventRow> reservationEvents
    )
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(userSettings);
        ArgumentNullException.ThrowIfNull(brewEquipmentUses);
        ArgumentNullException.ThrowIfNull(reservationEvents);

        ValidatePredecessor(predecessor);

        var addedTables = new[]
        {
            ActualResultFixtureProfileData.ComputeManifest(
                "user_settings",
                userSettings,
                EquipmentResourcesFixtureEncoder.EncodeUserSettings
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "brew_equipment_use",
                brewEquipmentUses,
                EquipmentResourcesFixtureEncoder.EncodeBrewEquipmentUse
            ),
            ActualResultFixtureProfileData.ComputeManifest(
                "reservation_event",
                reservationEvents,
                EquipmentResourcesFixtureEncoder.EncodeReservationEvent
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
                "Predecessor manifest does not match the exact set of 36 required predecessor tables.",
                nameof(predecessor)
            );
        }
    }
}
