using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetMaintenanceRegistryHistoryTests : IDisposable
{
    private const string genA = "30000000000000000000000000000001";
    private const string nonceA = "400000000000000000000000000000000000000000000001";
    private const string genBNew = "30000000000000000000000000000002";
    private const string nonceBNew = "400000000000000000000000000000000000000000000002";
    private const string genBPrior = "30000000000000000000000000000003";
    private const string nonceBPrior = "400000000000000000000000000000000000000000000003";
    private const string genUnrelated = "30000000000000000000000000000004";
    private const string nonceUnrelated = "400000000000000000000000000000000000000000000004";
    private const string alternateSchemaSha =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static readonly JsonSerializerOptions registryJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly Lazy<ReadDatabaseManifest> cachedManifestA = new(
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedManifestB = new(
        SessionAnalysisGetGuard.LoadAndVerifyTargetManifest
    );

    private readonly string tempRoot;
    private readonly SessionAnalysisGetPaths paths;
    private readonly ReadDatabaseManifest manifestA;
    private readonly ReadDatabaseManifest manifestB;
    private readonly ReadDatabaseRegistryEntry entryA;
    private readonly ReadDatabaseIdentity liveA;

    public SessionAnalysisGetMaintenanceRegistryHistoryTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "bb-sa-reghist-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "<Solution />");
        this.paths = SessionAnalysisGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);

        File.WriteAllText(
            this.paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=admin;Password=synthetic\"\n",
            new UTF8Encoding(false)
        );

        this.manifestA = cachedManifestA.Value;
        this.manifestB = cachedManifestB.Value;
        this.entryA = new ReadDatabaseRegistryEntry(
            genA,
            $"bbget_{genA}",
            101,
            $"bbgetr_{genA}",
            102,
            "srv-main",
            nonceA,
            "Ready",
            this.manifestA.SchemaSha256,
            this.manifestA.FixtureSha256,
            DateTimeOffset.UtcNow.AddHours(-2),
            null
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, this.entryA);
        this.liveA = ToIdentity(this.entryA);
        var bytesA = BuildSettingsBytes(this.entryA, SessionAnalysisGetGuard.PredecessorProfileId);
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, bytesA);
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            try
            {
                Directory.Delete(this.tempRoot, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    [Theory]
    [InlineData("Failed", "journal_missing_date")]
    [InlineData("Failed", "central_missing_date")]
    [InlineData("CleanedUp", "journal_missing_date")]
    [InlineData("CleanedUp", "central_missing_date")]
    [InlineData("Ready", "journal_unexpected_date")]
    [InlineData("Ready", "central_unexpected_date")]
    public async Task Rejects_contradictory_physical_cleanup_date_across_central_and_journal_for_target_manifest(
        string stage,
        string direction
    )
    {
        var createdAt = DateTimeOffset.UtcNow.AddHours(-1);
        var cleanedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var baseEntry = new ReadDatabaseRegistryEntry(
            genBPrior,
            $"bbget_{genBPrior}",
            811,
            $"bbgetr_{genBPrior}",
            812,
            "srv-main",
            nonceBPrior,
            stage,
            this.manifestB.SchemaSha256,
            this.manifestB.FixtureSha256,
            createdAt,
            cleanedAt
        );

        var (centralEntry, journalEntry) = direction switch
        {
            "journal_missing_date" => (
                baseEntry with
                {
                    CleanedUpAtUtc = cleanedAt,
                },
                baseEntry with
                {
                    CleanedUpAtUtc = null,
                }
            ),
            "central_missing_date" => (
                baseEntry with
                {
                    CleanedUpAtUtc = null,
                },
                baseEntry with
                {
                    CleanedUpAtUtc = cleanedAt,
                }
            ),
            "journal_unexpected_date" => (
                baseEntry with
                {
                    CleanedUpAtUtc = null,
                },
                baseEntry with
                {
                    CleanedUpAtUtc = cleanedAt,
                }
            ),
            "central_unexpected_date" => (
                baseEntry with
                {
                    CleanedUpAtUtc = cleanedAt,
                },
                baseEntry with
                {
                    CleanedUpAtUtc = null,
                }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };

        this.WritePhysicalCentralAndJournal(centralEntry, journalEntry);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException(
                        "Must not provision on contradictory cleanup evidence."
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("InconsistentTargetRegistryEntry", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Theory]
    [InlineData("Failed")]
    [InlineData("CleanedUp")]
    public async Task Allows_consistent_terminal_target_history_when_central_and_journal_both_record_cleanup_date(
        string stage
    )
    {
        var priorTerminal = new ReadDatabaseRegistryEntry(
            genBPrior,
            $"bbget_{genBPrior}",
            811,
            $"bbgetr_{genBPrior}",
            812,
            "srv-main",
            nonceBPrior,
            stage,
            this.manifestB.SchemaSha256,
            this.manifestB.FixtureSha256,
            DateTimeOffset.UtcNow.AddHours(-1),
            DateTimeOffset.UtcNow.AddMinutes(-30)
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, priorTerminal);

        var entryB = NewReadyEntryB(this.manifestB, genBNew, 831, 832, nonceBNew);
        var provisioned = false;

        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genBNew, result.Generation);
    }

    [Theory]
    [InlineData("different_fixture")]
    [InlineData("different_schema")]
    public async Task Allows_unrelated_manifest_terminal_entry_without_cleanup_date(string mode)
    {
        var schemaSha =
            mode == "different_schema" ? alternateSchemaSha : this.manifestB.SchemaSha256;
        var fixtureSha =
            mode == "different_fixture"
                ? this.manifestA.FixtureSha256
                : this.manifestB.FixtureSha256;

        var unrelated = new ReadDatabaseRegistryEntry(
            genUnrelated,
            $"bbget_{genUnrelated}",
            841,
            $"bbgetr_{genUnrelated}",
            842,
            "srv-main",
            nonceUnrelated,
            "Failed",
            schemaSha,
            fixtureSha,
            DateTimeOffset.UtcNow.AddHours(-1),
            null
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, unrelated);

        var entryB = NewReadyEntryB(this.manifestB, genBNew, 851, 852, nonceBNew);
        var provisioned = false;

        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genBNew, result.Generation);
    }

    [Fact]
    public async Task Rejects_isolated_creation_when_central_record_contains_unknown_field_without_echoing_field_or_value()
    {
        const string unknownField = "operatorNote";
        const string unknownValue = "sensitive-operator-note-42";

        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var rootArray = JsonNode.Parse(File.ReadAllText(registryPath))!.AsArray();
        rootArray[0]!.AsObject()[unknownField] = unknownValue;
        File.WriteAllText(
            registryPath,
            rootArray.ToJsonString(registryJsonOptions),
            new UTF8Encoding(false)
        );

        // Ordinary registry loading still succeeds and is not hardened against unknown fields.
        var normalLoaded = ReadDatabaseRegistry.LoadEntries(this.paths.RegistryDirectory);
        Assert.Single(normalLoaded, e => e.Generation == genA);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException(
                        "Must not provision when central has unknown fields."
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("UnreconciledRegistryHistory", ex.FailureKind);
        Assert.DoesNotContain(unknownField, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(unknownValue, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(unknownField, ex.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(unknownValue, ex.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_isolated_creation_when_central_record_contains_duplicate_stage_without_echoing_value()
    {
        const string earlierStage = "CleanedUp";
        const string authoritativeStageMember = "\"stage\": \"Ready\"";

        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var rawJson = File.ReadAllText(registryPath);
        var stageIndex = rawJson.IndexOf(authoritativeStageMember, StringComparison.Ordinal);
        Assert.True(stageIndex >= 0);
        Assert.Equal(
            stageIndex,
            rawJson.LastIndexOf(authoritativeStageMember, StringComparison.Ordinal)
        );
        var duplicateStageJson = rawJson.Insert(
            stageIndex,
            $"\"stage\": \"{earlierStage}\",\n    "
        );
        File.WriteAllText(registryPath, duplicateStageJson, new UTF8Encoding(false));

        // Ordinary registry loading still accepts the last stage property.
        var normalLoaded = ReadDatabaseRegistry.LoadEntries(this.paths.RegistryDirectory);
        var loadedA = Assert.Single(normalLoaded, e => e.Generation == genA);
        Assert.Equal("Ready", loadedA.Stage);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException(
                        "Must not provision when central has duplicate stage property."
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("UnreconciledRegistryHistory", ex.FailureKind);
        Assert.DoesNotContain(earlierStage, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(earlierStage, ex.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Allows_existing_B_reuse_when_central_record_contains_unknown_field_and_preserves_central_bytes()
    {
        var existingB = NewReadyEntryB(this.manifestB, genBNew, 861, 862, nonceBNew);
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, existingB);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        File.WriteAllBytes(
            this.paths.TargetSettingsPathB,
            BuildSettingsBytes(existingB, SessionAnalysisGetGuard.TargetProfileId)
        );

        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var rootArray = JsonNode.Parse(File.ReadAllText(registryPath))!.AsArray();
        rootArray[0]!.AsObject()["operatorNote"] = "keep-on-reuse";
        File.WriteAllText(
            registryPath,
            rootArray.ToJsonString(registryJsonOptions),
            new UTF8Encoding(false)
        );
        var registryBytesBefore = File.ReadAllBytes(registryPath);
        var provisioned = false;

        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(existingB)),
            new SessionAnalysisGetSeed(),
            (_, _) =>
            {
                provisioned = true;
                throw new InvalidOperationException("Must not provision during reuse.");
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.False(provisioned);
        Assert.True(result.ReusedExisting);
        Assert.Equal(genBNew, result.Generation);
        Assert.Equal(registryBytesBefore, File.ReadAllBytes(registryPath));
    }

    [Fact]
    public async Task Rejects_prepare_when_same_stage_CleanedUp_has_matching_dates_but_central_database_oid_zero_vs_journal_821()
    {
        var createdAt = DateTimeOffset.UtcNow.AddHours(-1);
        var cleanedAt = DateTimeOffset.UtcNow.AddMinutes(-20);
        var centralCleaned = new ReadDatabaseRegistryEntry(
            genBPrior,
            $"bbget_{genBPrior}",
            0,
            $"bbgetr_{genBPrior}",
            822,
            "srv-main",
            nonceBPrior,
            "CleanedUp",
            this.manifestB.SchemaSha256,
            this.manifestB.FixtureSha256,
            createdAt,
            cleanedAt
        );
        var journalCleaned = centralCleaned with { DatabaseOid = 821 };
        this.WritePhysicalCentralAndJournal(centralCleaned, journalCleaned);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException(
                        "Must not provision when central OID differs from journal."
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("UnreconciledRegistryHistory", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    private void WritePhysicalCentralAndJournal(
        ReadDatabaseRegistryEntry centralPrior,
        ReadDatabaseRegistryEntry journalPrior
    )
    {
        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var journalPath = Path.Combine(
            this.paths.RegistryDirectory,
            $"{journalPrior.Generation}.stage.json"
        );
        File.WriteAllText(
            registryPath,
            JsonSerializer.Serialize(new[] { this.entryA, centralPrior }, registryJsonOptions),
            new UTF8Encoding(false)
        );
        File.WriteAllText(
            journalPath,
            JsonSerializer.Serialize(journalPrior, registryJsonOptions),
            new UTF8Encoding(false)
        );
    }

    private ReadDatabaseIdentity PublishReadyEntryB(
        SessionAnalysisProvisionRequest request,
        ReadDatabaseRegistryEntry entryB
    )
    {
        request.OnReadyBeforePublish(entryB);
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
        Directory.CreateDirectory(Path.GetDirectoryName(request.TargetSettingsPathB)!);
        File.WriteAllBytes(
            request.TargetSettingsPathB,
            BuildSettingsBytes(entryB, request.FixtureProfileId)
        );
        return ToIdentity(entryB);
    }

    private static ReadDatabaseRegistryEntry NewReadyEntryB(
        ReadDatabaseManifest manifestB,
        string generation,
        uint dbOid,
        uint roleOid,
        string nonce
    ) =>
        new(
            generation,
            $"bbget_{generation}",
            dbOid,
            $"bbgetr_{generation}",
            roleOid,
            "srv-main",
            nonce,
            "Ready",
            manifestB.SchemaSha256,
            manifestB.FixtureSha256,
            DateTimeOffset.UtcNow,
            null
        );

    private static ReadDatabaseIdentity ToIdentity(ReadDatabaseRegistryEntry entry) =>
        new(
            entry.Generation,
            entry.DatabaseName,
            entry.DatabaseOid,
            entry.ReaderRoleName,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce,
            entry.SchemaSha256,
            entry.FixtureSha256
        );

    private static byte[] BuildSettingsBytes(ReadDatabaseRegistryEntry entry, string profileId)
    {
        var text =
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database={entry.DatabaseName};Username={entry.ReaderRoleName};Password=synthetic\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{entry.Generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{entry.DatabaseOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{entry.ReaderRoleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{entry.ServerIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{entry.OwnershipNonce}\"\n"
            + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n";
        return new UTF8Encoding(false).GetBytes(text);
    }

    private static Dictionary<string, byte[]> SnapshotDirectoryFiles(string directory)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (!Directory.Exists(directory))
        {
            return result;
        }

        foreach (
            var path in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
        )
        {
            var name = Path.GetFileName(path);
            if (string.Equals(name, "lifecycle.lock", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result[name] = File.ReadAllBytes(path);
        }

        return result;
    }

    private sealed class FakeReader(params ReadDatabaseIdentity[] identities)
        : IActualResultGetReader
    {
        private readonly Dictionary<string, ReadDatabaseIdentity> byGeneration =
            identities.ToDictionary(i => i.Generation, StringComparer.Ordinal);

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            _ = expectedManifest;
            _ = cancellationToken;
            if (!this.byGeneration.TryGetValue(settings.Generation, out var identity))
            {
                throw new InvalidOperationException(
                    $"Unexpected generation {settings.Generation}."
                );
            }

            return Task.FromResult(identity);
        }
    }
}
