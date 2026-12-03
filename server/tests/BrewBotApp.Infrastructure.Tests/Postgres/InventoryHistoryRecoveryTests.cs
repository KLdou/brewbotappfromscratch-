using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryRecoveryTests
{
    private const string sourceProfile = "brew-measurement-v1";
    private const string targetProfile = "inventory-history-v1";
    private const string sourceHash =
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a";
    private const string targetHash =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";
    private const string sourceProfileLine =
        "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-measurement-v1\"";
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly string[] imageNames =
    [
        "journal.after.json",
        "journal.before.json",
        "registry.after.json",
        "registry.before.json",
        "settings.after.env",
        "settings.before.env",
    ];

    [Fact]
    public async Task Inventory_history_preimages_and_candidate_images_preserve_everything_except_hash_and_profile()
    {
        using var files = new SyntheticFiles();
        var before = files.LiveBytes();
        var record = await files.Prepare();

        Assert.Equal(files.Baseline, record.Baseline);
        Assert.Equal(targetHash, record.TargetFixtureSha256);
        Assert.Equal(imageNames, record.ImageSha256.Keys.Order(StringComparer.Ordinal));
        foreach (var name in imageNames)
        {
            Assert.Equal(Hash(files.Image(name)), record.ImageSha256[name]);
        }

        Assert.True(record.OriginalReaderCanLogin);
        Assert.True(File.Exists(files.Marker));
        AssertLiveEqual(before, files.LiveBytes());

        var expectedText = Encoding
            .UTF8.GetString(before[0])
            .Replace(
                sourceProfileLine,
                "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"inventory-history-v1\"",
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
    [InlineData("\"", "\r\n", true, true)]
    [InlineData("'", "\r\n", false, true)]
    [InlineData("", "\n", false, false)]
    public async Task Settings_profile_replacement_preserves_bom_quoting_comments_whitespace_and_newline_state(
        string quote,
        string newline,
        bool bom,
        bool trailingNewline
    )
    {
        using var files = new SyntheticFiles();
        var original = File.ReadAllText(files.Settings).TrimEnd('\r', '\n');
        var source = $"  brewbot_test_read_fixture_profile \t=  {quote}{sourceProfile}{quote}  ";
        var candidate = $"  brewbot_test_read_fixture_profile \t=  {quote}{targetProfile}{quote}  ";
        var before = original
            .Replace(sourceProfileLine, source, StringComparison.Ordinal)
            .Replace("\n", newline, StringComparison.Ordinal);
        if (trailingNewline)
        {
            before += newline;
        }
        var after = before.Replace(source, candidate, StringComparison.Ordinal);
        var encoding = new UTF8Encoding(bom);
        File.WriteAllBytes(
            files.Settings,
            encoding.GetPreamble().Concat(encoding.GetBytes(before)).ToArray()
        );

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
    [InlineData(1200)]
    [InlineData(1201)]
    [InlineData(12000)]
    [InlineData(12001)]
    public async Task Candidate_settings_replacement_preserves_multibyte_bom_encodings(int codePage)
    {
        using var files = new SyntheticFiles();
        var encoding = Encoding.GetEncoding(codePage);
        Assert.NotEmpty(encoding.GetPreamble());
        var sourceText = File.ReadAllText(files.Settings)
            .Replace("\n", "\r\n", StringComparison.Ordinal)
            .Replace(
                "# brew-measurement-v1 in this comment must remain exact",
                "# История склада — brew-measurement-v1",
                StringComparison.Ordinal
            );
        var candidateText = sourceText.Replace(
            sourceProfileLine,
            "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"inventory-history-v1\"",
            StringComparison.Ordinal
        );
        var sourceBytes = encoding.GetPreamble().Concat(encoding.GetBytes(sourceText)).ToArray();
        var candidateBytes = encoding
            .GetPreamble()
            .Concat(encoding.GetBytes(candidateText))
            .ToArray();
        File.WriteAllBytes(files.Settings, sourceBytes);

        await files.Prepare();
        Assert.Equal(sourceBytes, files.Image("settings.before.env"));
        Assert.Equal(candidateBytes, files.Image("settings.after.env"));

        await files.Publish(BrewPlanFixtureDataState.Candidate);
        Assert.Equal(candidateBytes, File.ReadAllBytes(files.Settings));
        Assert.Equal(
            targetProfile,
            ReadTestDatabaseSettings.FromSources(null, null, files.Settings).FixtureProfileId
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=brew-session-detail-v1")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=inventory-history-v1")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE=\" brew-measurement-v1 \"")]
    [InlineData(
        "BREWBOT_TEST_READ_FIXTURE_PROFILE=brew-measurement-v1\nbrewbot_test_read_fixture_profile=brew-measurement-v1"
    )]
    public async Task Preparation_rejects_missing_wrong_whitespace_or_duplicate_profile_keys(
        string profileLines
    )
    {
        using var files = new SyntheticFiles();
        File.WriteAllText(
            files.Settings,
            File.ReadAllText(files.Settings)
                .Replace(sourceProfileLine, profileLines, StringComparison.Ordinal)
        );
        var before = files.LiveBytes();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.PrepareAsync(
                files.Settings,
                files.RegistryDirectory,
                files.Evidence,
                files.Baseline
            )
        );

        AssertLiveEqual(before, files.LiveBytes());
        Assert.False(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Candidate_publication_preserves_registry_membership_order_and_credentials()
    {
        using var files = new SyntheticFiles();
        var originalConnection = ReadTestDatabaseSettings
            .FromSources(null, null, files.Settings)
            .ReadConnectionString;
        await files.Prepare();

        await files.Publish(BrewPlanFixtureDataState.Candidate);

        var expected = files.Baseline with { FixtureSha256 = targetHash };
        Assert.Equal(
            expected,
            JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                File.ReadAllBytes(files.Journal),
                json
            )
        );
        Assert.Equal(
            new[] { files.OtherBefore, expected, files.OtherAfter },
            JsonSerializer.Deserialize<ReadDatabaseRegistryEntry[]>(
                File.ReadAllBytes(files.Registry),
                json
            )
        );
        var settings = ReadTestDatabaseSettings.FromSources(null, null, files.Settings);
        Assert.Equal(targetProfile, settings.FixtureProfileId);
        Assert.Equal(originalConnection, settings.ReadConnectionString);
        Assert.Equal((uint)101, settings.ExpectedDatabaseOid);
        Assert.Equal((uint)202, settings.ExpectedReaderRoleOid);

        await files.Complete(BrewPlanFixtureDataState.Candidate);
        Assert.False(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData(0, BrewPlanFixtureDataState.Baseline)]
    [InlineData(1, BrewPlanFixtureDataState.Baseline)]
    [InlineData(2, BrewPlanFixtureDataState.Baseline)]
    [InlineData(0, BrewPlanFixtureDataState.Candidate)]
    [InlineData(1, BrewPlanFixtureDataState.Candidate)]
    [InlineData(2, BrewPlanFixtureDataState.Candidate)]
    public async Task Partial_metadata_publication_converges_replay_safely_for_both_states(
        int partialIndex,
        BrewPlanFixtureDataState targetState
    )
    {
        using var files = new SyntheticFiles();
        var originalBefore = files.LiveBytes();
        await files.Prepare();

        string[] livePaths = [files.Settings, files.Journal, files.Registry];
        string[] afterImageNames =
        [
            "settings.after.env",
            "journal.after.json",
            "registry.after.json",
        ];
        string[] beforeImageNames =
        [
            "settings.before.env",
            "journal.before.json",
            "registry.before.json",
        ];

        File.WriteAllBytes(livePaths[partialIndex], files.Image(afterImageNames[partialIndex]));

        await files.Publish(targetState);
        await files.Publish(targetState);

        var expectedNames =
            targetState == BrewPlanFixtureDataState.Baseline ? beforeImageNames : afterImageNames;
        for (var i = 0; i < livePaths.Length; i++)
        {
            Assert.Equal(files.Image(expectedNames[i]), File.ReadAllBytes(livePaths[i]));
        }
        if (targetState == BrewPlanFixtureDataState.Baseline)
        {
            AssertLiveEqual(originalBefore, files.LiveBytes());
        }

        Assert.True(File.Exists(files.Marker));
        await files.Complete(targetState);
        Assert.False(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wrong_transition_cannot_reinterpret_a_valid_recovery_marker(
        bool inventoryMarker
    )
    {
        using var files = new SyntheticFiles(inventoryMarker);
        await files.Prepare();

        IBrewPlanFixtureRecoveryStore wrong = inventoryMarker
            ? new BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition.Measurement)
            : new BrewPlanFixtureRecoveryStore(
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            wrong.ReadValidatedAsync(files.Settings, files.RegistryDirectory, files.Evidence)
        );
        Assert.True(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData("journal.before.json", false)]
    [InlineData("registry.before.json", false)]
    [InlineData("settings.before.env", false)]
    [InlineData("journal.after.json", false)]
    [InlineData("registry.after.json", false)]
    [InlineData("settings.after.env", false)]
    [InlineData("journal.before.json", true)]
    [InlineData("registry.before.json", true)]
    [InlineData("settings.before.env", true)]
    [InlineData("journal.after.json", true)]
    [InlineData("registry.after.json", true)]
    [InlineData("settings.after.env", true)]
    public async Task Missing_or_tampered_image_blocks_recovery_without_changing_live_files_or_marker(
        string imageName,
        bool deleteImage
    )
    {
        using var files = new SyntheticFiles();
        await files.Prepare();
        var before = files.LiveBytes();
        var imagePath = Path.Combine(files.Evidence, imageName);
        if (deleteImage)
        {
            File.Delete(imagePath);
        }
        else
        {
            File.AppendAllText(imagePath, "tampered");
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.ReadValidatedAsync(files.Settings, files.RegistryDirectory, files.Evidence)
        );
        AssertLiveEqual(before, files.LiveBytes());
        Assert.True(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Wrong_evidence_directory_and_rehashed_settings_drift_are_rejected()
    {
        using var files = new SyntheticFiles();
        await files.Prepare();

        var wrongEvidence = Path.Combine(
            files.Root,
            ".artifacts",
            "brew-plan-fixtures-01",
            "other-run"
        );
        Directory.CreateDirectory(wrongEvidence);
        foreach (var name in imageNames)
        {
            File.Copy(Path.Combine(files.Evidence, name), Path.Combine(wrongEvidence, name));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.ReadValidatedAsync(files.Settings, files.RegistryDirectory, wrongEvidence)
        );

        var afterPath = Path.Combine(files.Evidence, "settings.after.env");
        File.AppendAllText(afterPath, "# tampered comment\n");
        var marker = JsonSerializer.Deserialize<BrewPlanFixtureRecoveryRecord>(
            File.ReadAllBytes(files.Marker),
            json
        )!;
        var hashes = marker.ImageSha256.ToDictionary(pair => pair.Key, pair => pair.Value);
        hashes["settings.after.env"] = Hash(File.ReadAllBytes(afterPath));
        File.WriteAllText(
            files.Marker,
            JsonSerializer.Serialize(marker with { ImageSha256 = hashes }, json)
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Store.ReadValidatedAsync(files.Settings, files.RegistryDirectory, files.Evidence)
        );
        Assert.True(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("journal")]
    [InlineData("registry")]
    public async Task Foreign_live_metadata_is_not_overwritten_and_marker_is_retained(string item)
    {
        using var files = new SyntheticFiles();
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
            files.Publish(BrewPlanFixtureDataState.Candidate)
        );
        Assert.Equal(foreign, File.ReadAllBytes(path));
        Assert.True(File.Exists(files.Marker));
    }

    [Fact]
    public async Task Marker_remains_until_all_live_metadata_files_match_selected_side()
    {
        using var files = new SyntheticFiles();
        await files.Prepare();
        File.WriteAllBytes(files.Journal, files.Image("journal.after.json"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            files.Complete(BrewPlanFixtureDataState.Candidate)
        );
        Assert.True(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData(BrewPlanFixtureDataState.Baseline, false)]
    [InlineData(BrewPlanFixtureDataState.Candidate, false)]
    [InlineData(BrewPlanFixtureDataState.Baseline, true)]
    [InlineData(BrewPlanFixtureDataState.Candidate, true)]
    public async Task Recovery_workflow_retains_marker_and_metadata_when_reader_proof_fails_or_is_cancelled(
        BrewPlanFixtureDataState observedState,
        bool cancelled
    )
    {
        using var files = new SyntheticFiles();
        await files.Prepare();
        File.WriteAllBytes(files.Journal, files.Image("journal.after.json"));
        var liveBeforeAttempt = files.LiveBytes();
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );
        var options = new BrewPlanFixtureUpdateOptions(
            files.Settings,
            files.Settings,
            files.Evidence,
            files.RegistryDirectory,
            Recover: true
        );
        var beforeSettings = ReadTestDatabaseSettings.FromSources(
            null,
            null,
            Path.Combine(files.Evidence, "settings.before.env")
        );
        using var cts = new CancellationTokenSource();

        if (cancelled)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                updater.CompleteRecoveryFromClassifiedStateAsync(
                    options,
                    files.RegistryDirectory,
                    targetHash,
                    beforeSettings,
                    observedState,
                    (_, _, token) =>
                    {
                        cts.Cancel();
                        token.ThrowIfCancellationRequested();
                        return Task.CompletedTask;
                    },
                    cts.Token
                )
            );
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                updater.CompleteRecoveryFromClassifiedStateAsync(
                    options,
                    files.RegistryDirectory,
                    targetHash,
                    beforeSettings,
                    observedState,
                    (_, _, _) =>
                        throw new InvalidOperationException(
                            "Synthetic broken or missing reader proof."
                        )
                )
            );
        }

        AssertLiveEqual(liveBeforeAttempt, files.LiveBytes());
        Assert.True(File.Exists(files.Marker));
    }

    [Theory]
    [InlineData(BrewPlanFixtureDataState.Baseline, sourceProfile, sourceHash)]
    [InlineData(BrewPlanFixtureDataState.Candidate, targetProfile, targetHash)]
    public async Task Recovery_workflow_proves_expected_profile_converges_metadata_and_clears_marker(
        BrewPlanFixtureDataState observedState,
        string expectedProfile,
        string expectedHash
    )
    {
        using var files = new SyntheticFiles();
        await files.Prepare();
        File.WriteAllBytes(files.Settings, files.Image("settings.after.env"));
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );
        var options = new BrewPlanFixtureUpdateOptions(
            files.Settings,
            files.Settings,
            files.Evidence,
            files.RegistryDirectory,
            Recover: true
        );
        var beforeSettings = ReadTestDatabaseSettings.FromSources(
            null,
            null,
            Path.Combine(files.Evidence, "settings.before.env")
        );
        ReadTestDatabaseSettings? provenSettings = null;
        BrewPlanFixtureDataState? provenState = null;

        var result = await updater.CompleteRecoveryFromClassifiedStateAsync(
            options,
            files.RegistryDirectory,
            targetHash,
            beforeSettings,
            observedState,
            (readerSettings, state, _) =>
            {
                provenSettings = readerSettings;
                provenState = state;
                return Task.CompletedTask;
            }
        );

        Assert.NotNull(provenSettings);
        Assert.Equal(expectedProfile, provenSettings!.FixtureProfileId);
        Assert.Equal(observedState, provenState);
        Assert.True(result.Recovered);
        Assert.Equal(expectedHash, result.FixtureSha256);
        Assert.Equal(
            expectedProfile,
            ReadTestDatabaseSettings.FromSources(null, null, files.Settings).FixtureProfileId
        );
        Assert.False(File.Exists(files.Marker));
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
        public ReadDatabaseRegistryEntry OtherBefore { get; }
        public ReadDatabaseRegistryEntry OtherAfter { get; }
        public IBrewPlanFixtureRecoveryStore Store { get; }

        public SyntheticFiles(bool inventoryHistory = true)
        {
            this.cleanupParent = Path.GetFullPath(
                Path.Combine(FindRoot(), ".artifacts", "inventory-history-recovery-tests")
            );
            this.Root = Path.Combine(this.cleanupParent, Guid.NewGuid().ToString("N"));
            this.Baseline = BrewPlanFixtureMaintenanceGuardTests.Entry() with
            {
                FixtureSha256 = inventoryHistory
                    ? sourceHash
                    : "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c",
            };
            this.OtherBefore = this.Baseline with
            {
                Generation = new string('b', 32),
                DatabaseName = "bbget_" + new string('b', 32),
                ReaderRoleName = "bbgetr_" + new string('b', 32),
                DatabaseOid = 303,
                ReaderRoleOid = 404,
            };
            this.OtherAfter = this.Baseline with
            {
                Generation = new string('c', 32),
                DatabaseName = "bbget_" + new string('c', 32),
                ReaderRoleName = "bbgetr_" + new string('c', 32),
                DatabaseOid = 505,
                ReaderRoleOid = 606,
            };
            this.Store = inventoryHistory
                ? new BrewPlanFixtureRecoveryStore(
                    BrewPlanFixtureTransitionDefinition.InventoryHistory
                )
                : new BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition.Measurement);
            Directory.CreateDirectory(this.RegistryDirectory);
            File.WriteAllText(this.Journal, JsonSerializer.Serialize(this.Baseline, json));
            File.WriteAllText(
                this.Registry,
                JsonSerializer.Serialize(
                    new[] { this.OtherBefore, this.Baseline, this.OtherAfter },
                    json
                )
            );
            var connection = BrewPlanFixtureMaintenanceGuardTests
                .Connection()
                .Replace(
                    "synthetic-only",
                    "synthetic-inventory-history-password",
                    StringComparison.Ordinal
                );
            var profile = inventoryHistory ? sourceProfile : "brew-session-detail-v1";
            File.WriteAllText(
                this.Settings,
                "BREWBOT_TEST_READ_CONNECTION=\""
                    + connection
                    + "\"\nBREWBOT_TEST_READ_GENERATION=\""
                    + this.Baseline.Generation
                    + "\"\nBREWBOT_TEST_READ_DATABASE_OID=\"101\"\nBREWBOT_TEST_READ_ROLE_OID=\"202\"\nBREWBOT_TEST_READ_SERVER_IDENTITY=\"synthetic-server\"\nBREWBOT_TEST_READ_NONCE=\""
                    + this.Baseline.OwnershipNonce
                    + "\"\nBREWBOT_TEST_READ_FIXTURE_PROFILE=\""
                    + profile
                    + "\"\n# brew-measurement-v1 in this comment must remain exact\n"
            );
        }

        public Task<BrewPlanFixtureRecoveryRecord> Prepare() =>
            this.Store.PrepareAsync(
                this.Settings,
                this.RegistryDirectory,
                this.Evidence,
                this.Baseline
            );

        public Task Publish(BrewPlanFixtureDataState state) =>
            this.Store.PublishAsync(this.Settings, this.RegistryDirectory, this.Evidence, state);

        public Task Complete(BrewPlanFixtureDataState state) =>
            this.Store.CompleteAsync(this.Settings, this.RegistryDirectory, this.Evidence, state);

        public byte[] Image(string name) => File.ReadAllBytes(Path.Combine(this.Evidence, name));

        public byte[][] LiveBytes() =>
            [
                File.ReadAllBytes(this.Settings),
                File.ReadAllBytes(this.Journal),
                File.ReadAllBytes(this.Registry),
            ];

        private static string FindRoot()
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
