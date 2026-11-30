using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesRecoveryAdditionalTests
{
    private const string sourceProfile = "brew-plan-v1";
    private const string sourceHash =
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Theory]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("database-marker")]
    [InlineData("role-marker")]
    [InlineData("live-schema")]
    public void ValidateBaseline_resources_rejects_ownership_and_live_schema_mismatches(
        string defect
    )
    {
        var entry = BrewPlanFixtureMaintenanceGuardTests.Entry() with
        {
            FixtureSha256 = sourceHash,
        };
        var settings = ReadTestDatabaseSettings.Create(
            BrewPlanFixtureMaintenanceGuardTests.Connection(),
            entry.Generation,
            entry.DatabaseOid,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce,
            sourceProfile
        );
        var validMarker = $"BrewBotAppRead:v1:{entry.Generation}:{entry.OwnershipNonce}";
        var ownership = new EquipmentFixtureOwnershipSnapshot(
            entry.DatabaseName,
            defect == "database-oid" ? 999u : entry.DatabaseOid,
            entry.ReaderRoleName,
            defect == "role-oid" ? 999u : entry.ReaderRoleOid,
            defect == "server" ? "foreign-server" : entry.ServerIdentity,
            defect == "database-marker" ? null : validMarker,
            defect == "role-marker" ? "foreign-marker" : validMarker
        );
        var liveSchema = defect == "live-schema" ? new string('0', 64) : schemaHash;

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                settings,
                entry,
                ownership,
                liveSchema,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Theory]
    [InlineData(false, "schema")]
    [InlineData(false, "migrations")]
    [InlineData(true, "migrations")]
    public void ValidateManifests_resources_rejects_schema_and_migration_drift(
        bool targetSide,
        string defect
    )
    {
        var source = ReadFixtureProfiles.Resolve(sourceProfile).LoadExpectedManifest();
        var target = ReadFixtureProfiles.Resolve("brew-plan-resources-v1").LoadExpectedManifest();
        var manifest = targetSide ? target : source;
        manifest = defect switch
        {
            "schema" => manifest with { SchemaSha256 = new string('0', 64) },
            "migrations" => manifest with { Migrations = ["not-the-migration"] },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateManifests(
                targetSide ? source : manifest,
                targetSide ? manifest : target,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Fact]
    public void ClassifyData_resources_rejects_candidate_extra_tables_with_baseline_ingredient_count()
    {
        var sourceTables = ReadFixtureProfiles
            .Resolve(sourceProfile)
            .LoadExpectedManifest()
            .Tables.ToDictionary(table => table.TableName, StringComparer.Ordinal);
        var targetTables = ReadFixtureProfiles
            .Resolve("brew-plan-resources-v1")
            .LoadExpectedManifest()
            .Tables.ToList();
        var index = targetTables.FindIndex(table => table.TableName == "brew_plan_ingredient");
        targetTables[index] = sourceTables["brew_plan_ingredient"];

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ClassifyData(
                targetTables,
                BrewPlanFixtureTransitionDefinition.Resources
            )
        );
    }

    [Fact]
    public async Task Prepare_resources_rejects_legacy_baseline_hash_and_inner_quoted_whitespace()
    {
        using var files = new SyntheticFiles();
        var legacyBaseline = BrewPlanFixtureMaintenanceGuardTests.Entry();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.PrepareAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                legacyBaseline
            )
        );
        Assert.False(File.Exists(files.Marker));

        File.WriteAllText(
            files.Settings,
            File.ReadAllText(files.Settings)
                .Replace(
                    "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"",
                    "BREWBOT_TEST_READ_FIXTURE_PROFILE=\" brew-plan-v1 \"",
                    StringComparison.Ordinal
                )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.PrepareAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                files.Baseline
            )
        );
        Assert.False(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Prepare_resources_preserves_missing_trailing_newline_and_comments()
    {
        using var files = new SyntheticFiles();
        var withoutTrailingNewline = File.ReadAllText(files.Settings).TrimEnd('\r', '\n');
        File.WriteAllText(files.Settings, withoutTrailingNewline, new UTF8Encoding(false));

        await files.Store.PrepareAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            files.Baseline
        );

        var expectedAfter = withoutTrailingNewline.Replace(
            "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"",
            "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-resources-v1\"",
            StringComparison.Ordinal
        );
        Assert.Equal(
            Encoding.UTF8.GetBytes(withoutTrailingNewline),
            File.ReadAllBytes(Path.Combine(files.Evidence, "settings.before.env"))
        );
        Assert.Equal(
            Encoding.UTF8.GetBytes(expectedAfter),
            File.ReadAllBytes(Path.Combine(files.Evidence, "settings.after.env"))
        );
    }

    [Theory]
    [InlineData(1200)]
    [InlineData(1201)]
    [InlineData(12000)]
    [InlineData(12001)]
    public async Task Resource_recovery_preserves_bom_marked_settings_accepted_by_the_reader(
        int codePage
    )
    {
        using var files = new SyntheticFiles();
        var encoding = Encoding.GetEncoding(codePage);
        Assert.NotEmpty(encoding.GetPreamble());
        const string sourceLine = "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"";
        const string candidateLine = "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-resources-v1\"";
        var sourceText = File.ReadAllText(files.Settings)
            .Replace("\n", "\r\n", StringComparison.Ordinal)
            .Replace("# keep comment", "# Вода — brew-plan-v1", StringComparison.Ordinal);
        var candidateText = sourceText.Replace(sourceLine, candidateLine, StringComparison.Ordinal);
        var sourceBytes = encoding.GetPreamble().Concat(encoding.GetBytes(sourceText)).ToArray();
        var candidateBytes = encoding
            .GetPreamble()
            .Concat(encoding.GetBytes(candidateText))
            .ToArray();
        File.WriteAllBytes(files.Settings, sourceBytes);
        Assert.Equal(
            "brew-plan-v1",
            ReadTestDatabaseSettings.FromSources(null, null, files.Settings).FixtureProfileId
        );

        await files.Store.PrepareAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            files.Baseline
        );
        Assert.Equal(
            sourceBytes,
            File.ReadAllBytes(Path.Combine(files.Evidence, "settings.before.env"))
        );
        Assert.Equal(
            candidateBytes,
            File.ReadAllBytes(Path.Combine(files.Evidence, "settings.after.env"))
        );

        await files.Store.PublishAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Candidate
        );
        Assert.Equal(candidateBytes, File.ReadAllBytes(files.Settings));
        Assert.Equal(
            "brew-plan-resources-v1",
            ReadTestDatabaseSettings.FromSources(null, null, files.Settings).FixtureProfileId
        );

        await files.Store.PublishAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            BrewPlanFixtureDataState.Baseline
        );
        Assert.Equal(sourceBytes, File.ReadAllBytes(files.Settings));
    }

    [Fact]
    public async Task ReadValidated_resources_rejects_rehashed_settings_after_with_comment_drift()
    {
        using var files = new SyntheticFiles();
        await files.Store.PrepareAsync(
            files.Settings,
            files.RegistryDirectory,
            files.Evidence,
            files.Baseline
        );
        var afterPath = Path.Combine(files.Evidence, "settings.after.env");
        File.AppendAllText(afterPath, "# tampered comment\n");
        var marker = JsonSerializer.Deserialize<BrewPlanFixtureRecoveryRecord>(
            File.ReadAllBytes(files.Marker),
            json
        )!;
        var hashes = marker.ImageSha256.ToDictionary(pair => pair.Key, pair => pair.Value);
        hashes["settings.after.env"] = Convert
            .ToHexString(SHA256.HashData(File.ReadAllBytes(afterPath)))
            .ToLowerInvariant();
        File.WriteAllText(
            files.Marker,
            JsonSerializer.Serialize(marker with { ImageSha256 = hashes }, json)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.ReadValidatedAsync(files.Settings, files.RegistryDirectory, files.Evidence)
        );
        Assert.True(File.Exists(files.Marker));
    }

    private sealed class SyntheticFiles : IDisposable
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
        public IBrewPlanFixtureRecoveryStore Store { get; }

        public SyntheticFiles()
        {
            this.cleanupParent = Path.GetFullPath(
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    ".artifacts",
                    "plan-resources-recovery-additional-tests"
                )
            );
            this.Root = Path.Combine(this.cleanupParent, Guid.NewGuid().ToString("N"));
            this.Baseline = BrewPlanFixtureMaintenanceGuardTests.Entry() with
            {
                FixtureSha256 = sourceHash,
            };
            this.Store = new BrewPlanFixtureRecoveryStore(
                BrewPlanFixtureTransitionDefinition.Resources
            );
            Directory.CreateDirectory(this.RegistryDirectory);
            File.WriteAllText(this.Journal, JsonSerializer.Serialize(this.Baseline, json));
            File.WriteAllText(
                this.Registry,
                JsonSerializer.Serialize(new[] { this.Baseline }, json)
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
                    + "\"\nBREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n# keep comment"
            );
        }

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
                throw new InvalidOperationException("Owned synthetic cleanup identity mismatch.");
            }
            Directory.Delete(full, recursive: true);
        }
    }
}
