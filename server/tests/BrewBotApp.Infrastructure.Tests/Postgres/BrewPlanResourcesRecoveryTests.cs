using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesRecoveryTests
{
    private const string targetHash =
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367";
    private const string sourceProfileLine = "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"";
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public async Task Resource_preimages_and_candidate_images_preserve_everything_except_hash_and_profile()
    {
        using var files = new Files(resources: true);
        var before = files.Bytes();
        var record = await files.Prepare();
        Assert.Equal(files.Baseline, record.Baseline);
        Assert.Equal(targetHash, record.TargetFixtureSha256);
        string[] expectedImages =
        [
            "journal.after.json",
            "journal.before.json",
            "registry.after.json",
            "registry.before.json",
            "settings.after.env",
            "settings.before.env",
        ];
        Assert.Equal(expectedImages, record.ImageSha256.Keys.Order(StringComparer.Ordinal));
        foreach (var name in expectedImages)
        {
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(files.Image(name))).ToLowerInvariant(),
                record.ImageSha256[name]
            );
        }
        Assert.True(record.OriginalReaderCanLogin);
        Assert.True(File.Exists(files.Marker));
        Assert.Equal(before[0], File.ReadAllBytes(files.Settings));
        Assert.Equal(before[1], File.ReadAllBytes(files.Journal));
        Assert.Equal(before[2], File.ReadAllBytes(files.Registry));
        var expectedText = Encoding
            .UTF8.GetString(before[0])
            .Replace(
                sourceProfileLine,
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-resources-v1\"",
                StringComparison.Ordinal
            );
        Assert.Equal(Encoding.UTF8.GetBytes(expectedText), files.Image("settings.after.env"));
        Assert.Equal(before[0], files.Image("settings.before.env"));
        Assert.Equal(
            files.Baseline with
            {
                FixtureSha256 = targetHash,
            },
            JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                files.Image("journal.after.json"),
                json
            )
        );
    }

    [Theory]
    [InlineData("\"", "\r\n", true)]
    [InlineData("'", "\r\n", false)]
    [InlineData("", "\n", false)]
    public async Task Resource_profile_value_replacement_preserves_the_original_settings_bytes(
        string quote,
        string newline,
        bool bom
    )
    {
        using var files = new Files(resources: true);
        var original = File.ReadAllText(files.Settings).TrimEnd('\n');
        var source = $"  brewbot_test_read_fixture_profile \t=  {quote}brew-plan-v1{quote}  ";
        var candidate =
            $"  brewbot_test_read_fixture_profile \t=  {quote}brew-plan-resources-v1{quote}  ";
        var before = original
            .Replace(sourceProfileLine, source, StringComparison.Ordinal)
            .Replace("\n", newline, StringComparison.Ordinal);
        var after = before.Replace(source, candidate, StringComparison.Ordinal);
        var encoding = new UTF8Encoding(bom);
        File.WriteAllText(files.Settings, before, encoding);

        await files.Prepare();

        Assert.Equal(
            encoding.GetPreamble().Concat(encoding.GetBytes(before)),
            files.Image("settings.before.env")
        );
        Assert.Equal(
            encoding.GetPreamble().Concat(encoding.GetBytes(after)),
            files.Image("settings.after.env")
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=brew-plan-resources-v1")]
    [InlineData(
        "BREWBOT_TEST_READ_FIXTURE_PROFILE=brew-plan-v1\nbrewbot_test_read_fixture_profile=brew-plan-v1"
    )]
    public async Task Resource_preparation_rejects_missing_wrong_or_duplicate_profile_keys(
        string profileLines
    )
    {
        using var files = new Files(resources: true);
        File.WriteAllText(
            files.Settings,
            File.ReadAllText(files.Settings)
                .Replace(sourceProfileLine, profileLines, StringComparison.Ordinal)
        );
        var before = files.Bytes();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.PrepareAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                files.Baseline
            )
        );

        var after = files.Bytes();
        for (var index = 0; index < before.Length; index++)
        {
            Assert.Equal(before[index], after[index]);
        }
        Assert.False(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Candidate_publication_preserves_registry_order_identity_and_reader_credentials()
    {
        using var files = new Files(resources: true);
        var originalConnection = ReadTestDatabaseSettings
            .FromSources(null, null, files.Settings)
            .ReadConnectionString;
        await files.Prepare();
        await files.Store.PublishAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Candidate
        );
        var expected = files.Baseline with { FixtureSha256 = targetHash };
        Assert.Equal(
            expected,
            JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                File.ReadAllBytes(files.Journal),
                json
            )
        );
        Assert.Equal(
            new[] { files.Other, expected },
            JsonSerializer.Deserialize<ReadDatabaseRegistryEntry[]>(
                File.ReadAllBytes(files.Registry),
                json
            )
        );
        var settings = ReadTestDatabaseSettings.FromSources(null, null, files.Settings);
        Assert.Equal("brew-plan-resources-v1", settings.FixtureProfileId);
        Assert.Equal(originalConnection, settings.ReadConnectionString);
        await files.Store.CompleteAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Candidate
        );
        Assert.False(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Baseline_recovery_restores_exact_preimages_including_current_plan_profile()
    {
        using var files = new Files(resources: true);
        var before = files.Bytes();
        await files.Prepare();
        File.WriteAllBytes(files.Settings, files.Image("settings.after.env"));
        File.WriteAllBytes(files.Journal, files.Image("journal.after.json"));
        await files.Store.PublishAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Baseline
        );
        var after = files.Bytes();
        for (var index = 0; index < 3; index++)
        {
            Assert.Equal(before[index], after[index]);
        }
        Assert.Equal(
            "brew-plan-v1",
            ReadTestDatabaseSettings.FromSources(null, null, files.Settings).FixtureProfileId
        );
        await files.Store.CompleteAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Baseline
        );
        Assert.False(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wrong_transition_recovery_cannot_reinterpret_a_valid_marker(
        bool resourceMarker
    )
    {
        using var files = new Files(resourceMarker);
        await files.Prepare();
        IBrewPlanFixtureRecoveryStore wrong = resourceMarker
            ? new BrewPlanFixtureRecoveryStore()
            : new BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition.Resources);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            wrong.ReadValidatedAsync(files.Settings, files.RegistryDirectory, files.Evidence)
        );
        Assert.True(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("journal")]
    [InlineData("registry")]
    public async Task Foreign_live_metadata_is_not_overwritten_during_resource_recovery(string item)
    {
        using var files = new Files(resources: true);
        await files.Prepare();
        var path = item switch
        {
            "settings" => files.Settings,
            "journal" => files.Journal,
            "registry" => files.Registry,
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        };
        var foreign = Encoding.UTF8.GetBytes("unrelated live metadata must remain exact");
        File.WriteAllBytes(path, foreign);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.PublishAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                BrewPlanFixtureDataState.Candidate
            )
        );
        Assert.Equal(foreign, File.ReadAllBytes(path));
        Assert.True(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Resource_marker_is_not_removed_until_selected_metadata_is_exact()
    {
        using var files = new Files(resources: true);
        await files.Prepare();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.CompleteAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                BrewPlanFixtureDataState.Candidate
            )
        );
        Assert.True(File.Exists(files.Marker));
    }

    private sealed class Files : IDisposable
    {
        private readonly string cleanupParent;
        public string Root { get; }
        public string Settings => Path.Combine(this.Root, ".env.get-tests.local");
        public string RegistryDirectory =>
            Path.Combine(this.Root, ".artifacts", "persistent-get-databases");
        public string Journal =>
            Path.Combine(this.RegistryDirectory, this.Baseline.Generation + ".stage.json");
        public string Registry => Path.Combine(this.RegistryDirectory, "registry.json");
        public string Evidence =>
            Path.Combine(this.Root, ".artifacts", "brew-plan-fixtures-01", "run");
        public string Marker =>
            Path.Combine(
                this.RegistryDirectory,
                this.Baseline.Generation + ".brew-plan-recovery.marker"
            );
        public ReadDatabaseRegistryEntry Baseline { get; }
        public ReadDatabaseRegistryEntry Other =>
            this.Baseline with
            {
                Generation = new string('b', 32),
                DatabaseName = "bbget_" + new string('b', 32),
                ReaderRoleName = "bbgetr_" + new string('b', 32),
                DatabaseOid = 303,
                ReaderRoleOid = 404,
            };
        public IBrewPlanFixtureRecoveryStore Store { get; }

        public Files(bool resources)
        {
            this.cleanupParent = Path.GetFullPath(
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    ".artifacts",
                    "plan-resources-recovery-tests"
                )
            );
            this.Root = Path.Combine(this.cleanupParent, Guid.NewGuid().ToString("N"));
            this.Baseline = BrewPlanFixtureMaintenanceGuardTests.Entry();
            if (resources)
            {
                this.Baseline = this.Baseline with
                {
                    FixtureSha256 =
                        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189",
                };
            }
            this.Store = resources
                ? new BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition.Resources)
                : new BrewPlanFixtureRecoveryStore();
            Directory.CreateDirectory(this.RegistryDirectory);
            File.WriteAllText(this.Journal, JsonSerializer.Serialize(this.Baseline, json));
            File.WriteAllText(
                this.Registry,
                JsonSerializer.Serialize(new[] { this.Other, this.Baseline }, json)
            );
            var connection = BrewPlanFixtureMaintenanceGuardTests
                .Connection()
                .Replace(
                    "synthetic-only",
                    "synthetic-brew-plan-v1-password",
                    StringComparison.Ordinal
                );
            File.WriteAllText(
                this.Settings,
                "BREWBOT_TEST_READ_CONNECTION=\""
                    + connection
                    + "\"\nBREWBOT_TEST_READ_GENERATION=\""
                    + this.Baseline.Generation
                    + "\"\nBREWBOT_TEST_READ_DATABASE_OID=\"101\"\nBREWBOT_TEST_READ_ROLE_OID=\"202\"\nBREWBOT_TEST_READ_SERVER_IDENTITY=\"synthetic-server\"\nBREWBOT_TEST_READ_NONCE=\""
                    + this.Baseline.OwnershipNonce
                    + "\"\n"
                    + (
                        resources
                            ? "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n# brew-plan-v1 in this comment must remain exact\n"
                            : ""
                    )
            );
        }

        public async Task<BrewPlanFixtureRecoveryRecord> Prepare()
        {
            BrewPlanFixtureRecoveryRecord? record = null;
            var error = await Record.ExceptionAsync(async () =>
            {
                record = await this.Store.PrepareAsync(
                    this.Settings,
                    this.RegistryDirectory,
                    this.Evidence,
                    this.Baseline
                );
            });
            Assert.Null(error);
            return Assert.IsType<BrewPlanFixtureRecoveryRecord>(record);
        }

        public byte[] Image(string name) => File.ReadAllBytes(Path.Combine(this.Evidence, name));

        public byte[][] Bytes() =>
            [
                File.ReadAllBytes(this.Settings),
                File.ReadAllBytes(this.Journal),
                File.ReadAllBytes(this.Registry),
            ];

        public void Dispose()
        {
            var full = Path.GetFullPath(this.Root);
            if (
                !full.StartsWith(
                    this.cleanupParent + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                )
                || (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0
            )
            {
                throw new InvalidOperationException("Owned synthetic cleanup identity mismatch");
            }
            Directory.Delete(full, recursive: true);
        }
    }
}
