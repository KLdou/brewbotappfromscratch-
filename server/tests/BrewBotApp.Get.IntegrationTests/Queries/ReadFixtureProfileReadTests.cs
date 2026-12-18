using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class ReadFixtureProfileReadTests
{
    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Unselected_profile_refuses_the_active_generation_using_only_reader_preflight()
    {
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile =
            configured.FixtureProfileId == ReadFixtureProfiles.BaselineId
                ? ReadFixtureProfiles.BrewPlanId
                : ReadFixtureProfiles.BaselineId;
        await AssertProfileRefusedAsync(configured, unselectedProfile);
    }

    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Resource_profile_and_predecessor_are_not_interchangeable_on_the_active_store()
    {
        const string resourceProfile = "brew-plan-resources-v1";
        Assert.Null(Record.Exception(() => ReadFixtureProfiles.Resolve(resourceProfile)));
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile =
            configured.FixtureProfileId == resourceProfile
                ? ReadFixtureProfiles.BrewPlanId
                : resourceProfile;
        await AssertProfileRefusedAsync(configured, unselectedProfile);
    }

    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Session_detail_and_resource_profiles_are_not_interchangeable_on_the_active_store()
    {
        const string detailProfile = "brew-session-detail-v1";
        Assert.Null(Record.Exception(() => ReadFixtureProfiles.Resolve(detailProfile)));
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile =
            configured.FixtureProfileId == detailProfile
                ? ReadFixtureProfiles.BrewPlanResourcesId
                : detailProfile;
        await AssertProfileRefusedAsync(configured, unselectedProfile);
    }

    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Measurement_and_session_detail_profiles_are_not_interchangeable_on_the_active_store()
    {
        const string measurementProfile = "brew-measurement-v1";
        Assert.Null(Record.Exception(() => ReadFixtureProfiles.Resolve(measurementProfile)));
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile =
            configured.FixtureProfileId == measurementProfile
                ? ReadFixtureProfiles.BrewSessionDetailId
                : measurementProfile;
        await AssertProfileRefusedAsync(configured, unselectedProfile);
    }

    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Inventory_history_and_measurement_profiles_are_not_interchangeable_on_the_active_store()
    {
        const string inventoryHistoryProfile = "inventory-history-v1";
        Assert.Null(Record.Exception(() => ReadFixtureProfiles.Resolve(inventoryHistoryProfile)));
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile =
            configured.FixtureProfileId == inventoryHistoryProfile
                ? ReadFixtureProfiles.BrewMeasurementId
                : inventoryHistoryProfile;
        await AssertProfileRefusedAsync(configured, unselectedProfile);
    }

    [Fact]
    [Trait("GetScenario", "fixture.profile")]
    public async Task Actual_results_and_inventory_history_profiles_are_not_interchangeable_on_the_active_store()
    {
        const string actualResultsProfile = "actual-results-v1";
        Assert.Null(Record.Exception(() => ReadFixtureProfiles.Resolve(actualResultsProfile)));
        var configured = ReadTestDatabaseSettings.Load(FindReaderEnv());
        var unselectedProfile = ActualResultFixtureMismatch.ResolveUnselectedProfile(
            configured.FixtureProfileId
        );

        var configuredManifest = ReadFixtureProfiles
            .Resolve(configured.FixtureProfileId)
            .LoadExpectedManifest();
        await using (var active = new ReadTestDatabase(configured))
        {
            var identity = await active.ValidateAsync();
            Assert.Equal(configuredManifest.SchemaSha256, identity.SchemaSha256);
            Assert.Equal(configuredManifest.FixtureSha256, identity.FixtureSha256);
        }

        var unselectedManifest = ReadFixtureProfiles
            .Resolve(unselectedProfile)
            .LoadExpectedManifest();

        var candidateSettings = ReadTestDatabaseSettings.Create(
            configured.ReadConnectionString,
            configured.Generation,
            configured.ExpectedDatabaseOid,
            configured.ExpectedReaderRoleOid,
            configured.ExpectedServerIdentity,
            configured.ExpectedOwnershipNonce,
            fixtureProfileId: unselectedProfile
        );
        await using var candidate = new ReadTestDatabase(candidateSettings);
        var error = await Record.ExceptionAsync(() => candidate.ValidateAsync());
        Assert.IsType<InvalidOperationException>(error);
        var leaksConnectionString = error!.Message.Contains(
            configured.ReadConnectionString,
            StringComparison.Ordinal
        );
        Assert.False(
            leaksConnectionString,
            "Refusal diagnostics must not contain the reader connection string."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                configured.FixtureProfileId,
                unselectedProfile,
                configuredManifest,
                unselectedManifest,
                error
            ),
            $"Unselected profile '{unselectedProfile}' refusal on active profile '{configured.FixtureProfileId}' did not match an expected mismatch reason."
        );
    }

    private static async Task AssertProfileRefusedAsync(
        ReadTestDatabaseSettings configured,
        string unselectedProfile
    )
    {
        var candidateSettings = ReadTestDatabaseSettings.Create(
            configured.ReadConnectionString,
            configured.Generation,
            configured.ExpectedDatabaseOid,
            configured.ExpectedReaderRoleOid,
            configured.ExpectedServerIdentity,
            configured.ExpectedOwnershipNonce,
            fixtureProfileId: unselectedProfile
        );
        await using var candidate = new ReadTestDatabase(candidateSettings);
        var error = await Record.ExceptionAsync(() => candidate.ValidateAsync());
        Assert.IsType<InvalidOperationException>(error);
        Assert.DoesNotContain(
            configured.ReadConnectionString,
            error!.Message,
            StringComparison.Ordinal
        );
        var expectedSchemaSha = ReadFixtureProfiles
            .Resolve(unselectedProfile)
            .LoadExpectedManifest()
            .SchemaSha256;
        var configuredSchemaSha = ReadFixtureProfiles
            .Resolve(configured.FixtureProfileId)
            .LoadExpectedManifest()
            .SchemaSha256;
        var isExactSchemaMismatch =
            !string.Equals(
                expectedSchemaSha,
                configuredSchemaSha,
                StringComparison.OrdinalIgnoreCase
            )
            && error.Message.Contains(
                $"Structural schema hash mismatch: expected '{expectedSchemaSha}', live '{configuredSchemaSha}'.",
                StringComparison.OrdinalIgnoreCase
            );
        Assert.True(
            error.Message.Contains("privileges", StringComparison.OrdinalIgnoreCase)
                || error.Message.Contains("drift", StringComparison.OrdinalIgnoreCase)
                || isExactSchemaMismatch,
            error.Message
        );
    }

    private static string FindReaderEnv()
    {
        var explicitPath =
            Environment.GetEnvironmentVariable("BREWBOT_TEST_READ_ENV_FILE")
            ?? Environment.GetEnvironmentVariable("BREWBOT_TEST_GET_ENV_FILE");
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return explicitPath;
        }
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, ".env.get-tests.local");
            if (File.Exists(path))
            {
                return path;
            }
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Required persistent reader configuration is missing");
    }
}
