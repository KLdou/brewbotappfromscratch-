using System.Diagnostics;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultReadFixtureProfileTests
{
    private const string profileId = "actual-results-v1";
    private const string manifestName = "actual-results-fixtures.manifest.json";
    private const string predecessorId = "inventory-history-v1";
    private const string predecessorManifestName = "inventory-history-fixtures.manifest.json";
    private const string predecessorAggregateDataSha =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";
    private const string schemaSha =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";
    private const string currentMigrationSourceSha256 =
        "6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919";
    private const string expectedAggregateDataSha =
        "7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7";
    private const string expectedFixtureSourceSha256 =
        "48b0aabb18f3d1cdb4dfb5a8667e8509d6714e2ffb8709a40ce3e5ec0e0840be";

    private static readonly string[] expectedMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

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

    private static readonly ReadTableManifest[] expectedReviewedTables =
    [
        new("app_user", 3, "55b8f59330338f8e8fed0bad44b9086262abeae50b6eec4185a727c883e6a442"),
        new("recipe", 10, "d63d2ae35535fce61b680bdb8eb4b6b39e9e1be627d32d720509d376661a11d1"),
        new(
            "recipe_version",
            12,
            "fa1c54bb3224a4e7e7fff32c77595ffa11ab73be458fdb0220f0c44ae3285a9a"
        ),
        new("brew_session", 9, "913102fb30a46637e790096493fc88c5912d20d9ee0b6ab31dbf4febaafef0bf"),
        new(
            "brew_calculation",
            7,
            "57c0b313dae2ea23057d9226508b7163ff5cebfd59590078f7ddadb86eff0ea5"
        ),
        new(
            "calculation_measurement_input",
            7,
            "bb65b484c98bf6d2f672caf0fa01531d07c10b31cc0be669eb5e71a674d880f2"
        ),
        new(
            "calculation_usage_input",
            1,
            "449c1543bb8c82cd13081164570c893f7e4ae050dbeeb970d6f80b3ab2144886"
        ),
    ];

    private static readonly string[] newActualResultSources =
    [
        "Postgres/Reads/ActualResultSessionFixtureQueries.cs",
        "Fixtures/Reads/ActualResultSessionFixtureEncoder.cs",
        "Fixtures/Reads/ActualResultFixtureIds.cs",
        "Fixtures/Reads/ActualResultFixtureData.cs",
        "Fixtures/Reads/ActualResultFixtureEncoder.cs",
        "Fixtures/Reads/ActualResultFixtureProfileData.cs",
        "Postgres/Reads/ActualResultFixtureQueries.cs",
        "Postgres/Reads/ActualResultReadFixtureProfile.cs",
    ];

    private static readonly string[] sources =
    [
        "Fixtures/Reads/BrewPlanFixtureIds.cs",
        "Fixtures/Reads/BrewPlanReadFixtureData.cs",
        "Fixtures/Reads/BrewPlanFixtureProfileData.cs",
        "Fixtures/Reads/DeterministicRowEncoder.cs",
        "Postgres/Reads/ReadFixtureProfiles.cs",
        "Postgres/Reads/BrewPlanReadFixtureProfile.cs",
        "Postgres/Reads/BrewPlanFixtureQueries.cs",
        "Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureIds.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureData.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureProfileData.cs",
        "Postgres/Reads/BrewPlanResourcesFixtureQueries.cs",
        "Postgres/Reads/BrewPlanResourcesReadFixtureProfile.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureData.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs",
        "Postgres/Reads/BrewSessionDetailFixtureQueries.cs",
        "Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs",
        "Fixtures/Reads/BrewMeasurementFixtureData.cs",
        "Fixtures/Reads/BrewMeasurementFixtureEncoder.cs",
        "Fixtures/Reads/BrewMeasurementFixtureProfileData.cs",
        "Postgres/Reads/BrewMeasurementFixtureQueries.cs",
        "Postgres/Reads/BrewMeasurementReadFixtureProfile.cs",
        "Fixtures/Reads/InventoryHistoryFixtureData.cs",
        "Fixtures/Reads/InventoryHistoryFixtureEncoder.cs",
        "Fixtures/Reads/InventoryHistoryFixtureProfileData.cs",
        "Postgres/Reads/InventoryHistoryFixtureQueries.cs",
        "Postgres/Reads/InventoryHistoryReadFixtureProfile.cs",
        .. newActualResultSources,
    ];

    [Fact]
    public void Profile_is_registered_with_exact_id_and_manifest_filename()
    {
        var profile = ActualResultsProfile();
        Assert.Equal(profileId, ReadFixtureProfiles.ActualResultsId);
        Assert.Equal(profileId, profile.Id);
        Assert.Equal(manifestName, ReadFixtureProfiles.GetManifestFileName(profileId));
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal(predecessorId, ReadFixtureProfiles.Resolve(predecessorId).Id);
        Assert.Equal(
            predecessorManifestName,
            ReadFixtureProfiles.GetManifestFileName(predecessorId)
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("ACTUAL-RESULTS-V1")]
    [InlineData(" actual-results-v1 ")]
    [InlineData("actual-results-v1 ")]
    [InlineData(" actual-results-v1")]
    [InlineData("actual-results-v2")]
    [InlineData("../actual-results-v1")]
    public void Noncanonical_profile_names_fail_closed(string choice)
    {
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(choice));
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GetManifestFileName(choice)
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GenerateExpectedManifest(choice)
        );
    }

    [Fact]
    public void Expected_manifest_uses_new_schema_sha_full_migrations_pinned_hashes_and_bundled_asset()
    {
        var profile = ActualResultsProfile();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var predecessor = ReadDatabaseManifest.FromJson(
            File.ReadAllText(FixturePath(predecessorManifestName))
        );

        Assert.Equal(1, expected.ManifestVersion);
        Assert.Equal(schemaSha, expected.SchemaSha256);
        Assert.Equal(expectedMigrations, expected.Migrations);
        Assert.Equal(currentMigrationSourceSha256, expected.MigrationSourceSha256);
        Assert.Equal(expectedFixtureSourceSha256, expected.FixtureSourceSha256);
        Assert.Equal(33, expected.Tables.Count);
        Assert.Equal(expectedTableNames, expected.Tables.Select(t => t.TableName).ToArray());

        Assert.Equal(predecessorAggregateDataSha, predecessor.FixtureSha256);
        Assert.Equal(expectedAggregateDataSha, expected.FixtureSha256);
        Assert.Equal(
            expectedAggregateDataSha,
            ReadDatabaseManifest.ComputeFixtureSha256(expected.Tables)
        );

        var expectedByName = expected.Tables.ToDictionary(t => t.TableName, StringComparer.Ordinal);
        foreach (var reviewed in expectedReviewedTables)
        {
            Assert.True(
                expectedByName.TryGetValue(reviewed.TableName, out var actual),
                $"Missing reviewed table '{reviewed.TableName}'."
            );
            Assert.Equal(reviewed, actual);
        }

        Assert.Equal(369L, expectedByName["canonical_ingredient"].RowCount);
        Assert.True(expected.Matches(profile.LoadExpectedManifest(), out var problem), problem);
        Assert.Equal(
            File.ReadAllBytes(FixturePath(manifestName)),
            File.ReadAllBytes(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reads", manifestName)
            )
        );
    }

    [Fact]
    public void Source_fingerprint_covers_all_36_files_and_detects_each_new_file_omission()
    {
        Assert.Equal(36, sources.Length);
        var baseline = ReadDatabaseManifest.LoadDefault();
        var expected = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        var supportRoot = Path.Combine(Root(), "server", "tests", "BrewBotApp.TestSupport");
        var sourceMap = sources.ToDictionary(
            path => path,
            path =>
                File.ReadAllBytes(
                    Path.Combine(supportRoot, path.Replace('/', Path.DirectorySeparatorChar))
                ),
            StringComparer.Ordinal
        );

        var recomputed = ReadFixtureProfileSourceFingerprint.Compute(
            profileId,
            baseline.FixtureSourceSha256,
            sourceMap
        );
        Assert.Equal(expected.FixtureSourceSha256, recomputed);

        foreach (var newSource in newActualResultSources)
        {
            var omitted = sourceMap
                .Where(pair => !string.Equals(pair.Key, newSource, StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var omittedHash = ReadFixtureProfileSourceFingerprint.Compute(
                profileId,
                baseline.FixtureSourceSha256,
                omitted
            );
            Assert.NotEqual(expected.FixtureSourceSha256, omittedHash);
        }
    }

    [Fact]
    public async Task Candidate_manifest_regenerates_byte_for_byte_from_current_source()
    {
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "actual-results-profile-registration",
            "regeneration-tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var isolatedOutput = Path.Combine(directory, manifestName);
        try
        {
            var result = await RunGeneratorAsync(isolatedOutput, profileId);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(
                File.ReadAllBytes(FixturePath(manifestName)),
                File.ReadAllBytes(isolatedOutput)
            );
            Assert.Equal(
                ReadFixtureProfiles.GenerateExpectedManifest(profileId).ToCrlfJson(),
                File.ReadAllText(FixturePath(manifestName))
            );
        }
        finally
        {
            if (File.Exists(isolatedOutput))
            {
                File.Delete(isolatedOutput);
            }
            if (
                Directory.Exists(directory)
                && !Directory.EnumerateFileSystemEntries(directory).Any()
            )
            {
                Directory.Delete(directory);
            }
        }
    }

    [Fact]
    public void Current_manifest_preserves_observed_drift_and_requires_explicit_inputs()
    {
        var profile = ActualResultsProfile();
        var expected = profile.LoadExpectedManifest();
        var mutatedTables = expected
            .Tables.Select(t =>
                t.TableName == "brew_calculation" ? t with { RowCount = t.RowCount + 1 } : t
            )
            .ToArray();
        var observed = profile.CreateCurrentManifest(
            expected.SchemaSha256,
            expected.Migrations,
            mutatedTables
        );

        Assert.False(expected.Matches(observed, out var diff));
        Assert.Contains("brew_calculation", diff, StringComparison.Ordinal);

        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(null!, expected.Migrations, expected.Tables)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(expected.SchemaSha256, null!, expected.Tables)
        );
        Assert.Throws<ArgumentNullException>(() =>
            profile.CreateCurrentManifest(expected.SchemaSha256, expected.Migrations, null!)
        );
    }

    [Fact]
    public async Task Settings_publisher_round_trips_actual_results_profile_in_synthetic_env_file()
    {
        var directory = Path.Combine(
            Root(),
            ".artifacts",
            "actual-results-profile-registration",
            "settings-tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, ".env.get-tests.local");
        const string generation = "0123456789abcdef0123456789abcdef";
        const string connection =
            "Host=synthetic;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=synthetic";
        try
        {
            await ReadSettingsPublisher.PublishAsync(
                path,
                connection,
                generation,
                11,
                22,
                "1234",
                new string('a', 48),
                fixtureProfileId: profileId
            );
            var settings = ReadTestDatabaseSettings.FromSources(null, null, path);
            Assert.Equal(profileId, settings.FixtureProfileId);
            Assert.Equal(generation, settings.Generation);
            Assert.Equal(11u, settings.ExpectedDatabaseOid);
            Assert.Equal(22u, settings.ExpectedReaderRoleOid);
            Assert.Contains(
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"actual-results-v1\"\n",
                File.ReadAllText(path),
                StringComparison.Ordinal
            );
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            if (
                Directory.Exists(directory)
                && !Directory.EnumerateFileSystemEntries(directory).Any()
            )
            {
                Directory.Delete(directory);
            }
        }
    }

    [Fact]
    public async Task Cancellation_precedes_null_connection_guard_without_database_access()
    {
        var profile = ActualResultsProfile();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, cancelled.Token)
        );
        await using var unconfigured = new NpgsqlConnection();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(unconfigured, cancelled.Token)
        );
        var error = await Assert.ThrowsAsync<ArgumentNullException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!)
        );
        Assert.Equal("connection", error.ParamName);
    }

    private static IReadFixtureProfile ActualResultsProfile()
    {
        IReadFixtureProfile? profile = null;
        Assert.Null(Record.Exception(() => profile = ReadFixtureProfiles.Resolve(profileId)));
        return Assert.IsAssignableFrom<IReadFixtureProfile>(profile);
    }

    private static async Task<(int ExitCode, string Output)> RunGeneratorAsync(
        string target,
        string profile
    )
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(typeof(ReadFixtureProfiles).Assembly.Location);
        start.ArgumentList.Add("generate-manifest");
        start.ArgumentList.Add(target);
        start.ArgumentList.Add("--fixture-profile");
        start.ArgumentList.Add(profile);
        using var process =
            Process.Start(start)
            ?? throw new InvalidOperationException("Could not start manifest generator.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(deadline.Token);
            return (process.ExitCode, await output + await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    private static string FixturePath(string name) =>
        Path.Combine(
            Root(),
            "server",
            "tests",
            "BrewBotApp.TestSupport",
            "Fixtures",
            "Reads",
            name
        );

    private static string Root()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root is unavailable.");
    }
}
