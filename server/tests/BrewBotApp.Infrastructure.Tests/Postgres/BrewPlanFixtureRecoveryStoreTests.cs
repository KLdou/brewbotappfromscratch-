using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureRecoveryStoreTests
{
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly string[] imageNames =
    [
        "journal.before.json",
        "registry.before.json",
        "settings.before.env",
        "journal.after.json",
        "registry.after.json",
        "settings.after.env",
    ];

    [Fact]
    public async Task Prepare_saves_six_hashed_images_before_exposing_immutable_recovery_marker()
    {
        using var fixture = new Files();
        var before = File.ReadAllBytes(fixture.Settings);
        var record = await fixture.Prepare();
        Assert.Equal(fixture.Baseline, record.Baseline);
        Assert.Equal(
            BrewPlanFixtureMaintenanceGuardTests.CandidateHash,
            record.TargetFixtureSha256
        );
        Assert.True(record.OriginalReaderCanLogin);
        Assert.Equal(Path.GetFullPath(fixture.Evidence), record.EvidenceDirectory);
        Assert.Equal(imageNames.Order(), record.ImageSha256.Keys.Order());
        Assert.True(File.Exists(fixture.Marker), "Durable recovery marker is absent.");
        foreach (var name in imageNames)
        {
            Assert.True(
                File.Exists(Path.Combine(fixture.Evidence, name)),
                "Saved image is absent: " + name
            );
            Assert.Equal(
                record.ImageSha256[name],
                Hash(File.ReadAllBytes(Path.Combine(fixture.Evidence, name)))
            );
        }
        Assert.Equal(before, File.ReadAllBytes(fixture.Settings));
        Assert.Equal(before, fixture.Image("settings.before.env"));
        var afterSettings = ReadTestDatabaseSettings.FromSources(
            null,
            null,
            Path.Combine(fixture.Evidence, "settings.after.env")
        );
        Assert.Equal(ReadFixtureProfiles.BrewPlanId, afterSettings.FixtureProfileId);
        Assert.Equal(
            ReadTestDatabaseSettings.FromSources(null, null, fixture.Settings).ReadConnectionString,
            afterSettings.ReadConnectionString
        );
        Assert.Equal((uint)101, afterSettings.ExpectedDatabaseOid);
        Assert.Equal((uint)202, afterSettings.ExpectedReaderRoleOid);
    }

    [Fact]
    public async Task Candidate_publication_changes_only_target_hash_and_profile_then_completes()
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        await fixture.Publish(BrewPlanFixtureDataState.Candidate);
        var stage = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            File.ReadAllBytes(fixture.Journal),
            jsonOptions
        );
        var entries = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry[]>(
            File.ReadAllBytes(fixture.Registry),
            jsonOptions
        )!;
        Assert.Equal(
            fixture.Baseline with
            {
                FixtureSha256 = BrewPlanFixtureMaintenanceGuardTests.CandidateHash,
            },
            stage
        );
        Assert.Equal(fixture.Other, entries[0]);
        Assert.Equal(stage, entries[1]);
        Assert.Equal(2, entries.Length);
        Assert.Equal(
            ReadFixtureProfiles.BrewPlanId,
            ReadTestDatabaseSettings.FromSources(null, null, fixture.Settings).FixtureProfileId
        );
        Assert.True(File.Exists(fixture.Marker));
        await fixture.Complete(BrewPlanFixtureDataState.Candidate);
        Assert.False(File.Exists(fixture.Marker));
        Assert.All(
            imageNames,
            name => Assert.True(File.Exists(Path.Combine(fixture.Evidence, name)))
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Interrupted_publication_can_restore_exact_original_bytes(
        int alreadyPublishedFile
    )
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        var targets = new[] { fixture.Journal, fixture.Registry, fixture.Settings };
        var names = new[] { "journal", "registry", "settings" };
        File.WriteAllBytes(
            targets[alreadyPublishedFile],
            fixture.Image(
                names[alreadyPublishedFile]
                    + ".after."
                    + (alreadyPublishedFile == 2 ? "env" : "json")
            )
        );
        Assert.NotNull(await fixture.Read());
        await fixture.Publish(BrewPlanFixtureDataState.Baseline);
        for (var i = 0; i < targets.Length; i++)
        {
            Assert.Equal(
                fixture.Image(names[i] + ".before." + (i == 2 ? "env" : "json")),
                File.ReadAllBytes(targets[i])
            );
        }
        await fixture.Complete(BrewPlanFixtureDataState.Baseline);
        Assert.False(File.Exists(fixture.Marker));
    }

    [Theory]
    [InlineData("journal.before.json")]
    [InlineData("registry.before.json")]
    [InlineData("settings.before.env")]
    [InlineData("journal.after.json")]
    [InlineData("registry.after.json")]
    [InlineData("settings.after.env")]
    public async Task Every_corrupt_saved_image_blocks_recovery_without_changing_live_files(
        string name
    )
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        var before = fixture.LiveBytes();
        File.AppendAllText(Path.Combine(fixture.Evidence, name), "tampered");
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Read());
        AssertLiveEqual(before, fixture.LiveBytes());
        Assert.True(File.Exists(fixture.Marker));
    }

    [Theory]
    [InlineData("stage")]
    [InlineData("unrelated-registry-entry")]
    [InlineData("settings")]
    [InlineData("marker-target")]
    [InlineData("marker-original-login")]
    [InlineData("marker-path")]
    public async Task Unrecognized_live_metadata_and_marker_claims_cannot_be_reconciled(
        string defect
    )
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        switch (defect)
        {
            case "stage":
                File.AppendAllText(fixture.Journal, " ");
                break;
            case "settings":
                File.AppendAllText(fixture.Settings, "# unexpected concurrent edit\n");
                break;
            case "unrelated-registry-entry":
                File.WriteAllText(
                    fixture.Registry,
                    JsonSerializer.Serialize(
                        new[]
                        {
                            fixture.Other with
                            {
                                FixtureSha256 = new string('0', 64),
                            },
                            fixture.Baseline,
                        },
                        jsonOptions
                    )
                );
                break;
            default:
                var marker = JsonSerializer.Deserialize<BrewPlanFixtureRecoveryRecord>(
                    File.ReadAllBytes(fixture.Marker),
                    jsonOptions
                )!;
                marker = defect switch
                {
                    "marker-target" => marker with { TargetFixtureSha256 = new string('0', 64) },
                    "marker-original-login" => marker with { OriginalReaderCanLogin = false },
                    "marker-path" => marker with { EvidenceDirectory = fixture.Root },
                    _ => throw new ArgumentOutOfRangeException(nameof(defect)),
                };
                File.WriteAllText(fixture.Marker, JsonSerializer.Serialize(marker, jsonOptions));
                break;
        }
        var before = fixture.LiveBytes();
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Read());
        AssertLiveEqual(before, fixture.LiveBytes());
        Assert.True(File.Exists(fixture.Marker));
    }

    [Fact]
    public async Task Completion_cannot_remove_marker_while_files_are_on_different_sides()
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        File.WriteAllBytes(fixture.Journal, fixture.Image("journal.after.json"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Complete(BrewPlanFixtureDataState.Candidate)
        );
        Assert.True(File.Exists(fixture.Marker));
    }

    [Fact]
    public async Task Existing_marker_and_evidence_are_not_overwritten_by_another_prepare()
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        var marker = File.ReadAllBytes(fixture.Marker);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Prepare());
        Assert.Equal(marker, File.ReadAllBytes(fixture.Marker));
    }

    [Theory]
    [InlineData("journal.before.json")]
    [InlineData("journal.after.json")]
    [InlineData("registry.after.json")]
    [InlineData("settings.after.env")]
    public async Task Rehashed_images_still_must_preserve_the_authorized_transition(string name)
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        var imagePath = Path.Combine(fixture.Evidence, name);
        if (name.StartsWith("journal"))
        {
            var entry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                fixture.Image(name),
                jsonOptions
            )!;
            File.WriteAllText(
                imagePath,
                JsonSerializer.Serialize(entry with { DatabaseOid = 999 }, jsonOptions)
            );
        }
        else if (name.StartsWith("registry"))
        {
            var entries = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry[]>(
                fixture.Image(name),
                jsonOptions
            )!;
            entries[0] = entries[0] with { FixtureSha256 = new string('0', 64) };
            File.WriteAllText(imagePath, JsonSerializer.Serialize(entries, jsonOptions));
        }
        else
        {
            File.WriteAllText(
                imagePath,
                File.ReadAllText(imagePath).Replace("synthetic-only", "changed-synthetic-password")
            );
        }
        var marker = JsonSerializer.Deserialize<BrewPlanFixtureRecoveryRecord>(
            File.ReadAllBytes(fixture.Marker),
            jsonOptions
        )!;
        var hashes = marker.ImageSha256.ToDictionary(pair => pair.Key, pair => pair.Value);
        hashes[name] = Hash(File.ReadAllBytes(imagePath));
        File.WriteAllText(
            fixture.Marker,
            JsonSerializer.Serialize(marker with { ImageSha256 = hashes }, jsonOptions)
        );
        var before = fixture.LiveBytes();
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Read());
        AssertLiveEqual(before, fixture.LiveBytes());
        Assert.True(File.Exists(fixture.Marker));
    }

    [Fact]
    public async Task Prepare_rejects_settings_with_oid_different_from_independent_baseline()
    {
        using var fixture = new Files();
        File.WriteAllText(
            fixture.Settings,
            File.ReadAllText(fixture.Settings).Replace("\"101\"", "\"999\"")
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Prepare());
        Assert.False(File.Exists(fixture.Marker));
    }

    [Fact]
    public async Task Rehashed_matching_before_and_after_settings_must_still_match_baseline_identity()
    {
        using var fixture = new Files();
        await fixture.PrepareAndAssertImages();
        var record = JsonSerializer.Deserialize<BrewPlanFixtureRecoveryRecord>(
            File.ReadAllBytes(fixture.Marker),
            jsonOptions
        )!;
        var hashes = record.ImageSha256.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var name in new[] { "settings.before.env", "settings.after.env" })
        {
            var path = Path.Combine(fixture.Evidence, name);
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"101\"", "\"999\""));
            hashes[name] = Hash(File.ReadAllBytes(path));
        }
        File.WriteAllText(
            fixture.Marker,
            JsonSerializer.Serialize(record with { ImageSha256 = hashes }, jsonOptions)
        );
        File.WriteAllBytes(fixture.Settings, fixture.Image("settings.before.env"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Read());
        Assert.True(File.Exists(fixture.Marker));
    }

    private static void AssertLiveEqual(byte[][] expected, byte[][] actual)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i]);
        }
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class Files : IDisposable
    {
        private readonly IBrewPlanFixtureRecoveryStore store = new BrewPlanFixtureRecoveryStore();
        public string Root { get; } =
            Path.GetFullPath(
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    ".artifacts",
                    "brew-plan-maintenance-tests",
                    Guid.NewGuid().ToString("N")
                )
            );
        public string Settings => Path.Combine(this.Root, ".env.get-tests.local");
        public string RegistryDirectory =>
            Path.Combine(this.Root, ".artifacts", "persistent-get-databases");
        public string Registry => Path.Combine(this.RegistryDirectory, "registry.json");
        public string Journal =>
            Path.Combine(this.RegistryDirectory, this.Baseline.Generation + ".stage.json");
        public string Marker =>
            Path.Combine(
                this.RegistryDirectory,
                this.Baseline.Generation + ".brew-plan-recovery.marker"
            );
        public string Evidence =>
            Path.Combine(this.Root, ".artifacts", "brew-plan-fixtures-01", "run");
        public ReadDatabaseRegistryEntry Baseline { get; } =
            BrewPlanFixtureMaintenanceGuardTests.Entry();
        public ReadDatabaseRegistryEntry Other =>
            this.Baseline with
            {
                Generation = new string('b', 32),
                DatabaseName = "bbget_" + new string('b', 32),
                ReaderRoleName = "bbgetr_" + new string('b', 32),
                DatabaseOid = 303,
                ReaderRoleOid = 404,
            };

        public Files()
        {
            Directory.CreateDirectory(this.RegistryDirectory);
            File.WriteAllText(
                this.Registry,
                JsonSerializer.Serialize(new[] { this.Other, this.Baseline }, jsonOptions)
            );
            File.WriteAllText(this.Journal, JsonSerializer.Serialize(this.Baseline, jsonOptions));
            File.WriteAllText(
                this.Settings,
                "BREWBOT_TEST_READ_CONNECTION=\""
                    + BrewPlanFixtureMaintenanceGuardTests.Connection()
                    + "\"\nBREWBOT_TEST_READ_GENERATION=\""
                    + this.Baseline.Generation
                    + "\"\nBREWBOT_TEST_READ_DATABASE_OID=\"101\"\nBREWBOT_TEST_READ_ROLE_OID=\"202\"\nBREWBOT_TEST_READ_SERVER_IDENTITY=\"synthetic-server\"\nBREWBOT_TEST_READ_NONCE=\""
                    + this.Baseline.OwnershipNonce
                    + "\"\n"
            );
        }

        public Task<BrewPlanFixtureRecoveryRecord> Prepare() =>
            this.store.PrepareAsync(
                this.Settings,
                this.RegistryDirectory,
                this.Evidence,
                this.Baseline
            );

        public Task<BrewPlanFixtureRecoveryRecord> Read() =>
            this.store.ReadValidatedAsync(this.Settings, this.RegistryDirectory, this.Evidence);

        public Task Publish(BrewPlanFixtureDataState state) =>
            this.store.PublishAsync(this.Settings, this.RegistryDirectory, this.Evidence, state);

        public Task Complete(BrewPlanFixtureDataState state) =>
            this.store.CompleteAsync(this.Settings, this.RegistryDirectory, this.Evidence, state);

        public byte[] Image(string name) => File.ReadAllBytes(Path.Combine(this.Evidence, name));

        public byte[][] LiveBytes() =>
            [
                File.ReadAllBytes(this.Journal),
                File.ReadAllBytes(this.Registry),
                File.ReadAllBytes(this.Settings),
            ];

        public async Task PrepareAndAssertImages()
        {
            await this.Prepare();
            Assert.True(File.Exists(this.Marker), "Prepare did not save a recovery marker.");
            Assert.All(
                imageNames,
                name =>
                    Assert.True(
                        File.Exists(Path.Combine(this.Evidence, name)),
                        "Prepare did not save image " + name
                    )
            );
        }

        public void Dispose()
        {
            var allowed =
                Path.GetFullPath(
                    Path.Combine(
                        Directory.GetCurrentDirectory(),
                        ".artifacts",
                        "brew-plan-maintenance-tests"
                    )
                ) + Path.DirectorySeparatorChar;
            if (
                !this.Root.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)
                || (File.GetAttributes(this.Root) & FileAttributes.ReparsePoint) != 0
            )
            {
                throw new InvalidOperationException("Test cleanup identity mismatch.");
            }
            Directory.Delete(this.Root, true);
        }
    }
}
