using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureProfileDataTests
{
    private static readonly string[] expectedTableNames =
    [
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
    ];

    [Fact]
    public void Computed_table_manifests_cover_exact_33_unique_tables_and_preserve_canonical_369()
    {
        var tables = ActualResultFixtureProfileData.ComputeTableManifests();
        Assert.Equal(33, tables.Count);
        Assert.Equal(expectedTableNames, tables.Select(t => t.TableName).ToArray());
        Assert.Equal(369L, tables.Single(t => t.TableName == "canonical_ingredient").RowCount);
        Assert.Equal(7L, tables.Single(t => t.TableName == "brew_calculation").RowCount);
        Assert.Equal(
            7L,
            tables.Single(t => t.TableName == "calculation_measurement_input").RowCount
        );
        Assert.Equal(1L, tables.Single(t => t.TableName == "calculation_usage_input").RowCount);
    }

    [Fact]
    public void Compose_replaces_app_user_and_session_hashes_and_detects_archived_at_and_boil_step_drift()
    {
        var predecessor = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        var users = ReadFixtureData
            .CreateUsers()
            .Concat(ActualResultFixtureData.CreateUsers())
            .ToList();
        var sessions = BrewPlanReadFixtureData
            .CreateBrewSessions()
            .Concat(ActualResultFixtureData.CreateBrewSessions())
            .ToList();
        var calculations = ActualResultFixtureData.CreateCalculations();
        var measInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var usageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        var composed = ActualResultFixtureProfileData.Compose(
            predecessor,
            users,
            sessions,
            calculations,
            measInputs,
            usageInputs
        );
        Assert.Equal(33, composed.Count);

        var appUserHashBefore = composed.Single(t => t.TableName == "app_user").ContentSha256;
        foreach (
            var ownerId in new[]
            {
                ReadFixtureIds.OwnerA,
                ReadFixtureIds.OwnerB,
                ActualResultFixtureIds.OwnerC,
            }
        )
        {
            var mutatedUsers = ReadFixtureData
                .CreateUsers()
                .Concat(ActualResultFixtureData.CreateUsers())
                .ToList();
            mutatedUsers.Single(u => u.Id == ownerId).ArchivedAt = new DateTimeOffset(
                2026,
                12,
                17,
                12,
                0,
                0,
                TimeSpan.Zero
            );
            var mutatedForUser = ActualResultFixtureProfileData.Compose(
                predecessor,
                mutatedUsers,
                sessions,
                calculations,
                measInputs,
                usageInputs
            );
            Assert.NotEqual(
                appUserHashBefore,
                mutatedForUser.Single(t => t.TableName == "app_user").ContentSha256
            );
        }

        var sessionHashBefore = composed.Single(t => t.TableName == "brew_session").ContentSha256;
        var mutatedSessions = BrewPlanReadFixtureData
            .CreateBrewSessions()
            .Concat(ActualResultFixtureData.CreateBrewSessions())
            .ToList();
        mutatedSessions.Single(s => s.Id == ActualResultFixtureIds.MainSession).BoilStepId = null;

        var mutated = ActualResultFixtureProfileData.Compose(
            predecessor,
            users,
            mutatedSessions,
            calculations,
            measInputs,
            usageInputs
        );
        Assert.NotEqual(
            sessionHashBefore,
            mutated.Single(t => t.TableName == "brew_session").ContentSha256
        );
    }

    [Fact]
    public void Compose_rejects_invalid_predecessor_shapes_unknown_replacements_and_null_inputs()
    {
        var predecessor = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        var users = ReadFixtureData
            .CreateUsers()
            .Concat(ActualResultFixtureData.CreateUsers())
            .ToList();
        var sessions = ActualResultFixtureData.CreateBrewSessions();
        var calcs = ActualResultFixtureData.CreateCalculations();
        var measInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var usageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        Assert.Throws<ArgumentNullException>(() =>
            ActualResultFixtureProfileData.Compose(
                null!,
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            ActualResultFixtureProfileData.Compose(
                predecessor,
                null!,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                predecessor.Take(29).ToArray(),
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                predecessor
                    .Append(new ReadTableManifest("extra_table", 0, new string('0', 64)))
                    .ToArray(),
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        var withDuplicate = predecessor.Take(29).Append(predecessor[0]).ToArray();
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                withDuplicate,
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        var recipeReplacedWithUnknown = predecessor
            .Where(t => t.TableName != "recipe")
            .Append(new ReadTableManifest("unknown_table", 0, new string('0', 64)))
            .ToArray();
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                recipeReplacedWithUnknown,
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        var withoutSession = predecessor
            .Where(t => t.TableName != "brew_session")
            .Append(new ReadTableManifest("extra_table", 0, new string('0', 64)))
            .ToArray();
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                withoutSession,
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
        var withCandidateAlreadyPresent = predecessor
            .Where(t => t.TableName != "water_profile")
            .Append(new ReadTableManifest("brew_calculation", 0, new string('0', 64)))
            .ToArray();
        Assert.Throws<ArgumentException>(() =>
            ActualResultFixtureProfileData.Compose(
                withCandidateAlreadyPresent,
                users,
                sessions,
                calcs,
                measInputs,
                usageInputs
            )
        );
    }
}
