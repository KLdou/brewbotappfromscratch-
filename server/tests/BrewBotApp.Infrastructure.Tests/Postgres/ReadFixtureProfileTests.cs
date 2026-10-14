using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadFixtureProfileTests
{
    private const string generation = "0123456789abcdef0123456789abcdef";
    private const string connection =
        "Host=synthetic;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=synthetic-profile-password";
    private const string nonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Theory]
    [InlineData(null, "baseline-v1", "read-fixtures.manifest.json")]
    [InlineData("baseline-v1", "baseline-v1", "read-fixtures.manifest.json")]
    [InlineData("brew-plan-v1", "brew-plan-v1", "brew-plan-fixtures.manifest.json")]
    public void Closed_profile_selects_matching_id_and_snapshot_name(
        string? input,
        string expected,
        string file
    )
    {
        Assert.Equal(expected, ReadFixtureProfiles.Resolve(input).Id);
        Assert.Equal(file, ReadFixtureProfiles.GetManifestFileName(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("BASELINE-V1")]
    [InlineData(" brew-plan-v1 ")]
    [InlineData("brew-plan-v2")]
    [InlineData("../brew-plan-v1")]
    [InlineData("synthetic-private-profile")]
    public void Unknown_profile_is_rejected_without_echoing_input(string input)
    {
        var resolveError = Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.Resolve(input)
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GetManifestFileName(input)
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadFixtureProfiles.GenerateExpectedManifest(input)
        );
        if (input == "synthetic-private-profile")
        {
            Assert.DoesNotContain(input, resolveError.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Baseline_expected_and_current_manifests_preserve_the_accepted_snapshot()
    {
        var expected = ReadDatabaseManifest.LoadDefault();
        var profile = ReadFixtureProfiles.Resolve();
        Assert.True(
            expected.Matches(profile.LoadExpectedManifest(), out var loadReason),
            loadReason
        );
        var generated = ReadFixtureProfiles.GenerateExpectedManifest();
        Assert.True(expected.Matches(generated, out var generateReason), generateReason);
        var current = profile.CreateCurrentManifest(
            expected.SchemaSha256,
            expected.Migrations,
            ReadFixtureData.ComputeTableManifests()
        );
        Assert.True(expected.Matches(current, out var currentReason), currentReason);
    }

    [Fact]
    public void Candidate_snapshot_contains_the_complete_combined_table_hashes()
    {
        var baseline = ReadDatabaseManifest.LoadDefault();
        var generated = ReadFixtureProfiles.GenerateExpectedManifest(
            ReadFixtureProfiles.BrewPlanId
        );
        Assert.Equal(18, generated.Tables.Count);
        Assert.Equal(baseline.SchemaSha256, generated.SchemaSha256);
        Assert.Equal(baseline.Migrations, generated.Migrations);
        Assert.Equal(baseline.MigrationSourceSha256, generated.MigrationSourceSha256);
        Assert.Equal(BrewPlanFixtureProfileData.ComputeTableManifests(), generated.Tables);
        Assert.Equal(
            ReadDatabaseManifest.ComputeFixtureSha256(generated.Tables),
            generated.FixtureSha256
        );
        Assert.Matches("^[0-9a-f]{64}$", generated.FixtureSourceSha256);
        Assert.NotEqual(baseline.FixtureSourceSha256, generated.FixtureSourceSha256);
        var profile = ReadFixtureProfiles.Resolve(ReadFixtureProfiles.BrewPlanId);
        Assert.True(generated.Matches(profile.LoadExpectedManifest(), out var reason), reason);
        Assert.True(
            generated.Matches(
                profile.CreateCurrentManifest(
                    generated.SchemaSha256,
                    generated.Migrations,
                    generated.Tables
                ),
                out var currentReason
            ),
            currentReason
        );
    }

    [Theory]
    [InlineData(null, "baseline-v1")]
    [InlineData("baseline-v1", "baseline-v1")]
    [InlineData("brew-plan-v1", "brew-plan-v1")]
    public void Settings_creation_retains_the_selected_closed_profile(
        string? input,
        string expected
    )
    {
        Assert.Equal(expected, Settings(input).FixtureProfileId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("BASELINE-V1")]
    public void Invalid_settings_profile_is_rejected_before_a_connection_can_be_opened(string input)
    {
        Assert.Throws<InvalidOperationException>(() => Settings(input));
    }

    [Fact]
    public void Legacy_six_key_file_defaults_to_baseline_and_candidate_key_is_recognized()
    {
        using var files = new OwnedFiles();
        File.WriteAllText(files.Env, SettingsText());
        Assert.Equal(
            ReadFixtureProfiles.BaselineId,
            ReadTestDatabaseSettings.FromSources(null, null, files.Env).FixtureProfileId
        );
        File.WriteAllText(
            files.Env,
            SettingsText() + "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n"
        );
        ReadTestDatabaseSettings? loaded = null;
        var error = Record.Exception(() =>
            loaded = ReadTestDatabaseSettings.FromSources(null, null, files.Env)
        );
        Assert.Null(error);
        Assert.Equal(ReadFixtureProfiles.BrewPlanId, loaded!.FixtureProfileId);
        Assert.Equal(
            ReadFixtureProfiles.BaselineId,
            ReadTestDatabaseSettings
                .FromSources(null, null, files.Env, ReadFixtureProfiles.BaselineId)
                .FixtureProfileId
        );
    }

    [Theory]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=\"\"\n")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=\"unknown\"\n")]
    [InlineData(
        "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"baseline-v1\"\nBREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n"
    )]
    public void Invalid_or_duplicate_file_profile_rejects_even_with_an_explicit_override(
        string extra
    )
    {
        using var files = new OwnedFiles();
        File.WriteAllText(files.Env, SettingsText() + extra);
        Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                null,
                null,
                files.Env,
                ReadFixtureProfiles.BaselineId
            )
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    public async Task Publisher_preserves_legacy_format_or_writes_matching_candidate_identity(
        string? profile
    )
    {
        using var files = new OwnedFiles();
        await ReadSettingsPublisher.PublishAsync(
            files.Env,
            connection,
            generation,
            11,
            22,
            "1234",
            nonce,
            fixtureProfileId: profile
        );
        var text = File.ReadAllText(files.Env);
        var expected =
            SettingsText()
            + (
                profile == ReadFixtureProfiles.BrewPlanId
                    ? "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n"
                    : ""
            );
        Assert.Equal(expected, text);
        Assert.Equal(
            profile ?? ReadFixtureProfiles.BaselineId,
            ReadTestDatabaseSettings.FromSources(null, null, files.Env).FixtureProfileId
        );
        if (profile == ReadFixtureProfiles.BrewPlanId)
        {
            await ReadSettingsPublisher.PublishAsync(
                files.Env,
                connection,
                generation,
                11,
                22,
                "1234",
                nonce,
                fixtureProfileId: profile
            );
            Assert.Equal(expected, File.ReadAllText(files.Env));
        }
    }

    [Fact]
    public async Task Unknown_profile_publication_does_not_replace_existing_settings()
    {
        using var files = new OwnedFiles();
        var original = Encoding.UTF8.GetBytes(SettingsText());
        File.WriteAllBytes(files.Env, original);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReadSettingsPublisher.PublishAsync(
                files.Env,
                connection,
                generation,
                11,
                22,
                "1234",
                nonce,
                fixtureProfileId: "unknown"
            )
        );
        Assert.Equal(original, File.ReadAllBytes(files.Env));
    }

    [Fact]
    public async Task Mismatched_profile_and_settings_are_rejected_without_opening_a_database()
    {
        var manifest = ReadDatabaseManifest.LoadDefault();
        ReadTestDatabase? database = null;
        try
        {
            var error = Record.Exception(() =>
                database = new ReadTestDatabase(
                    Settings(ReadFixtureProfiles.BaselineId),
                    manifest,
                    new TestProfile(ReadFixtureProfiles.BrewPlanId, manifest)
                )
            );
            Assert.IsType<InvalidOperationException>(error);
        }
        finally
        {
            if (database is not null)
            {
                await database.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Mismatched_expected_manifest_and_profile_are_rejected_without_opening_a_database()
    {
        var manifest = ReadDatabaseManifest.LoadDefault();
        ReadTestDatabase? database = null;
        try
        {
            var wrong = manifest with { FixtureSha256 = new string('f', 64) };
            var error = Record.Exception(() =>
                database = new ReadTestDatabase(
                    Settings(),
                    wrong,
                    new TestProfile(ReadFixtureProfiles.BaselineId, manifest)
                )
            );
            Assert.IsType<InvalidOperationException>(error);
        }
        finally
        {
            if (database is not null)
            {
                await database.DisposeAsync();
            }
        }
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    public async Task Cancellation_precedes_null_live_connection_validation(string profileId)
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var profile = ReadFixtureProfiles.Resolve(profileId);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(null!, source.Token)
        );
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    public async Task Null_live_connection_is_invalid_and_does_not_invoke_a_database(
        string profileId
    )
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            ReadFixtureProfiles.Resolve(profileId).ComputeLiveTableManifestsAsync(null!)
        );
    }

    [Fact]
    public void Source_fingerprint_uses_ordinal_paths_and_framed_content_hashes()
    {
        var baseline = new string('a', 64);
        var files = new Dictionary<string, byte[]>
        {
            ["z.cs"] = [0, 1, 2],
            ["a.cs"] = Encoding.UTF8.GetBytes("saved null and zero"),
        };
        var fields = new List<object?> { ReadFixtureProfiles.BrewPlanId, baseline };
        foreach (var item in files.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            fields.Add(item.Key);
            fields.Add(Convert.ToHexString(SHA256.HashData(item.Value)).ToLowerInvariant());
        }
        var expected = Convert
            .ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(DeterministicRowEncoder.EncodeRow(fields.ToArray()))
                )
            )
            .ToLowerInvariant();
        Assert.Equal(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                baseline,
                files
            )
        );
        Assert.Equal(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                baseline,
                files.Reverse().ToDictionary(pair => pair.Key, pair => pair.Value)
            )
        );
        Assert.NotEqual(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BaselineId,
                baseline,
                files
            )
        );
        Assert.NotEqual(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                new string('b', 64),
                files
            )
        );
        files["z.cs"][2] = 3;
        Assert.NotEqual(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                baseline,
                files
            )
        );
        files["renamed.cs"] = files["a.cs"];
        files.Remove("a.cs");
        Assert.NotEqual(
            expected,
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                baseline,
                files
            )
        );
    }

    [Fact]
    public void Invalid_fingerprint_inputs_are_rejected()
    {
        var files = new Dictionary<string, byte[]> { ["a.cs"] = [1] };
        Assert.Throws<ArgumentNullException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(null!, new string('a', 64), files)
        );
        Assert.Throws<ArgumentNullException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                null!,
                files
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                new string('a', 64),
                null!
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                "bad",
                files
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                new string('a', 64),
                new Dictionary<string, byte[]> { [""] = [1] }
            )
        );
        Assert.Throws<ArgumentException>(() =>
            ReadFixtureProfileSourceFingerprint.Compute(
                ReadFixtureProfiles.BrewPlanId,
                new string('a', 64),
                new Dictionary<string, byte[]> { ["a.cs"] = null! }
            )
        );
    }

    [Fact]
    public async Task Pure_cli_generates_the_candidate_snapshot_and_rejects_invalid_or_protected_targets()
    {
        using var files = new OwnedFiles();
        var target = Path.Combine(files.Directory, "brew-plan-fixtures.manifest.json");
        var success = await RunGenerator(target, "brew-plan-v1");
        Assert.Equal(0, success.ExitCode);
        Assert.Equal(18, ReadDatabaseManifest.FromJson(File.ReadAllText(target)).Tables.Count);

        var before = File.ReadAllBytes(target);
        var invalid = await RunGenerator(target, "unknown");
        Assert.NotEqual(0, invalid.ExitCode);
        Assert.Equal(before, File.ReadAllBytes(target));

        var protectedTarget = Path.Combine(files.Directory, "read-fixtures.manifest.json");
        File.WriteAllText(protectedTarget, "owned test marker");
        var protectedResult = await RunGenerator(protectedTarget, "brew-plan-v1");
        Assert.NotEqual(0, protectedResult.ExitCode);
        Assert.Equal("owned test marker", File.ReadAllText(protectedTarget));
    }

    private static ReadTestDatabaseSettings Settings(string? profile = null) =>
        ReadTestDatabaseSettings.Create(
            connection,
            generation,
            11,
            22,
            "1234",
            nonce,
            fixtureProfileId: profile
        );

    private static string SettingsText() =>
        $"BREWBOT_TEST_READ_CONNECTION=\"{connection}\"\nBREWBOT_TEST_READ_GENERATION=\"{generation}\"\nBREWBOT_TEST_READ_DATABASE_OID=\"11\"\nBREWBOT_TEST_READ_ROLE_OID=\"22\"\nBREWBOT_TEST_READ_SERVER_IDENTITY=\"1234\"\nBREWBOT_TEST_READ_NONCE=\"{nonce}\"\n";

    private static async Task<(int ExitCode, string Output)> RunGenerator(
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
            ?? throw new InvalidOperationException("Could not start pure manifest generator");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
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

    private sealed class TestProfile(string id, ReadDatabaseManifest manifest) : IReadFixtureProfile
    {
        public string Id => id;

        public ReadDatabaseManifest LoadExpectedManifest() => manifest;

        public ReadDatabaseManifest CreateCurrentManifest(
            string schemaSha256,
            IEnumerable<string> migrations,
            IEnumerable<ReadTableManifest> tables
        ) => manifest;

        public Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
            NpgsqlConnection connection,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Constructor test must never open a connection");
    }

    private sealed class OwnedFiles : IDisposable
    {
        public OwnedFiles()
        {
            var cursor = new DirectoryInfo(AppContext.BaseDirectory);
            while (
                cursor is not null
                && !File.Exists(Path.Combine(cursor.FullName, "server", "BrewBotApp.slnx"))
            )
            {
                cursor = cursor.Parent;
            }
            var root =
                cursor?.FullName ?? throw new InvalidOperationException("Repository root missing");
            this.Directory = Path.Combine(
                root,
                ".artifacts",
                "read-fixture-profiles",
                "codex-tests",
                Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(this.Directory);
        }

        public string Directory { get; }
        public string Env => Path.Combine(this.Directory, ".env.get-tests.local");

        public void Dispose()
        {
            foreach (var file in System.IO.Directory.EnumerateFiles(this.Directory))
            {
                File.Delete(file);
            }
            System.IO.Directory.Delete(this.Directory);
        }
    }
}
