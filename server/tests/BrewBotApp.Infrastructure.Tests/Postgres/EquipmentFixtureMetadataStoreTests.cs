using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureMetadataStoreTests : IDisposable
{
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string repoRoot;
    private readonly string testDir;
    private readonly string registryDir;
    private readonly string evidenceDir;
    private readonly EquipmentFixtureMetadataStore store;

    private const string targetGen = EquipmentFixtureUpdateGuard.AuthorizedGeneration;
    private const string targetDb = EquipmentFixtureUpdateGuard.AuthorizedDatabaseName;
    private const string targetRole = EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName;
    private const string baselineHash = EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256;
    private const string newHash = EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256;
    private const string schemaHash = EquipmentFixtureUpdateGuard.PinnedSchemaSha256;

    public EquipmentFixtureMetadataStoreTests()
    {
        this.repoRoot = FindRepositoryRoot();
        var scratchParent = Path.Combine(this.repoRoot, ".artifacts", "scratch");
        Directory.CreateDirectory(scratchParent);

        this.testDir = Path.Combine(
            scratchParent,
            "metadata-store-tests-" + Guid.NewGuid().ToString("N")
        );
        this.registryDir = Path.Combine(this.testDir, "registry");
        this.evidenceDir = Path.Combine(this.testDir, "evidence");
        Directory.CreateDirectory(this.registryDir);
        Directory.CreateDirectory(this.evidenceDir);
        this.store = new EquipmentFixtureMetadataStore();
    }

    public void Dispose()
    {
        if (Directory.Exists(this.testDir))
        {
            try
            {
                Directory.Delete(this.testDir, recursive: true);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Failed to clean up test directory '{this.testDir}': {ex.Message}",
                    ex
                );
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Could not locate repository root for tests.");
    }

    private static readonly DateTimeOffset fixedCreatedAt = new(
        2026,
        10,
        10,
        12,
        0,
        0,
        TimeSpan.Zero
    );

    private ReadDatabaseRegistryEntry CreateTargetEntry(
        string fixtureHash = baselineHash,
        string stage = "Ready",
        uint dbOid = 11111,
        uint roleOid = 22222,
        string serverId = "test-server-identity",
        string nonce = "0123456789abcdef0123456789abcdef0123456789abcdef",
        string schemaSha = schemaHash,
        DateTimeOffset? createdAt = null
    ) =>
        new(
            targetGen,
            targetDb,
            dbOid,
            targetRole,
            roleOid,
            serverId,
            nonce,
            stage,
            schemaSha,
            fixtureHash,
            createdAt ?? fixedCreatedAt
        );

    private ReadDatabaseRegistryEntry CreateOtherEntry() =>
        new(
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "bbget_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            33333,
            "bbgetr_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            44444,
            "other-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            DateTimeOffset.UtcNow.AddDays(-1)
        );

    private void SetupFiles(
        ReadDatabaseRegistryEntry stageEntry,
        List<ReadDatabaseRegistryEntry> registryEntries
    )
    {
        var stagePath = Path.Combine(this.registryDir, $"{stageEntry.Generation}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(stageEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(registryEntries, jsonOptions));
    }

    [Fact]
    public async Task TransitionAsync_completes_full_atomic_update_and_preserves_other_entries()
    {
        var targetEntry = this.CreateTargetEntry();
        var otherEntry = this.CreateOtherEntry();
        this.SetupFiles(targetEntry, [targetEntry, otherEntry]);

        await this.store.TransitionAsync(this.registryDir, targetEntry, newHash, this.evidenceDir);

        // Verify stage file updated
        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        var updatedStage = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            File.ReadAllText(stagePath),
            jsonOptions
        );
        Assert.NotNull(updatedStage);
        Assert.Equal(newHash, updatedStage.FixtureSha256);
        Assert.Equal("Ready", updatedStage.Stage);

        // Verify registry file updated
        var regPath = Path.Combine(this.registryDir, "registry.json");
        var updatedEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(regPath),
            jsonOptions
        );
        Assert.NotNull(updatedEntries);
        Assert.Equal(2, updatedEntries.Count);

        var updatedTarget = updatedEntries.First(e => e.Generation == targetGen);
        Assert.Equal(newHash, updatedTarget.FixtureSha256);

        var preservedOther = updatedEntries.First(e => e.Generation == otherEntry.Generation);
        Assert.Equal(otherEntry.FixtureSha256, preservedOther.FixtureSha256);

        // Verify evidence archived
        Assert.True(File.Exists(Path.Combine(this.evidenceDir, $"{targetGen}.stage.updated.json")));
        Assert.True(File.Exists(Path.Combine(this.evidenceDir, "registry.updated.json")));
    }

    [Fact]
    public async Task TransitionAsync_is_idempotent_on_retry_with_matching_identity()
    {
        var alreadyUpdatedTarget = this.CreateTargetEntry(fixtureHash: newHash);
        var otherEntry = this.CreateOtherEntry();
        this.SetupFiles(alreadyUpdatedTarget, [alreadyUpdatedTarget, otherEntry]);

        var baseEntry = this.CreateTargetEntry(); // caller passes verified entry
        await this.store.TransitionAsync(this.registryDir, baseEntry, newHash, this.evidenceDir);

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        var stage = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            File.ReadAllText(stagePath),
            jsonOptions
        );
        Assert.Equal(newHash, stage!.FixtureSha256);
    }

    [Theory]
    [InlineData(
        99999,
        22222,
        "test-server-identity",
        "0123456789abcdef0123456789abcdef0123456789abcdef",
        schemaHash
    )]
    [InlineData(
        11111,
        99999,
        "test-server-identity",
        "0123456789abcdef0123456789abcdef0123456789abcdef",
        schemaHash
    )]
    [InlineData(
        11111,
        22222,
        "wrong-server",
        "0123456789abcdef0123456789abcdef0123456789abcdef",
        schemaHash
    )]
    [InlineData(
        11111,
        22222,
        "test-server-identity",
        "wrong-nonce-wrong-nonce-wrong-nonce-wrong-nonce",
        schemaHash
    )]
    [InlineData(
        11111,
        22222,
        "test-server-identity",
        "0123456789abcdef0123456789abcdef0123456789abcdef",
        "altered-schema"
    )]
    public async Task TransitionAsync_rejects_altered_identity_fields_on_already_current_state(
        uint dbOid,
        uint roleOid,
        string serverId,
        string nonce,
        string schema
    )
    {
        var callerEntry = this.CreateTargetEntry();
        var corruptedDiskEntry = this.CreateTargetEntry(
            fixtureHash: newHash,
            dbOid: dbOid,
            roleOid: roleOid,
            serverId: serverId,
            nonce: nonce,
            schemaSha: schema
        );

        this.SetupFiles(corruptedDiskEntry, [corruptedDiskEntry]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(this.registryDir, callerEntry, newHash, this.evidenceDir)
        );
        Assert.Contains("match expected", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransitionAsync_rejects_duplicate_target_entries_in_registry()
    {
        var targetEntry = this.CreateTargetEntry();
        this.SetupFiles(targetEntry, [targetEntry, targetEntry]); // duplicate target entry

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(this.registryDir, targetEntry, newHash, this.evidenceDir)
        );
        Assert.Contains(
            "must contain exactly 1 entry",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task TransitionAsync_rejects_concurrent_stage_file_modification()
    {
        var targetEntry = this.CreateTargetEntry();
        this.SetupFiles(targetEntry, [targetEntry]);

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");

        // Concurrent edit occurs right before transition
        File.WriteAllText(stagePath, "{\"corrupted\": true}");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(this.registryDir, targetEntry, newHash, this.evidenceDir)
        );
        Assert.Contains("stage", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RecoverInterruptedTransitionAsync_completes_registry_update_when_stage_already_updated()
    {
        // Stage has new hash, registry still has old hash
        var stageEntry = this.CreateTargetEntry(fixtureHash: newHash);
        var registryTarget = this.CreateTargetEntry(fixtureHash: baselineHash);
        var otherEntry = this.CreateOtherEntry();
        this.SetupFiles(stageEntry, [registryTarget, otherEntry]);
        this.SetupEvidence(registryTarget, [otherEntry], phase: "MetadataPrepared");

        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            registryTarget,
            newHash,
            this.evidenceDir
        );

        Assert.True(recovered);

        // Verify registry file now updated
        var regPath = Path.Combine(this.registryDir, "registry.json");
        var updatedEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(regPath),
            jsonOptions
        );
        Assert.NotNull(updatedEntries);
        var updatedTarget = updatedEntries.First(e => e.Generation == targetGen);
        Assert.Equal(newHash, updatedTarget.FixtureSha256);

        // Verify evidence postimages exist
        Assert.True(File.Exists(Path.Combine(this.evidenceDir, $"{targetGen}.stage.updated.json")));
        Assert.True(File.Exists(Path.Combine(this.evidenceDir, "registry.updated.json")));
    }

    [Fact]
    public async Task RecoverInterruptedTransitionAsync_returns_false_when_already_fully_updated()
    {
        var baselineTarget = this.CreateTargetEntry(fixtureHash: baselineHash);
        var targetEntry = this.CreateTargetEntry(fixtureHash: newHash);
        this.SetupFiles(targetEntry, [targetEntry]);
        this.SetupEvidence(baselineTarget, phase: "MetadataPrepared");

        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            baselineTarget,
            newHash,
            this.evidenceDir
        );

        Assert.False(recovered);
    }

    private void SetupEvidence(
        ReadDatabaseRegistryEntry baseline,
        ReadDatabaseRegistryEntry[]? otherEntries = null,
        string phase = "MetadataPrepared"
    )
    {
        var preimagesDir = Path.Combine(this.evidenceDir, "preimages");
        Directory.CreateDirectory(preimagesDir);

        var allOldEntries = otherEntries is null
            ? new[] { baseline }
            : new[] { baseline }.Concat(otherEntries).ToArray();

        var stagePreimageBytes = JsonSerializer.SerializeToUtf8Bytes(baseline, jsonOptions);
        var registryPreimageBytes = JsonSerializer.SerializeToUtf8Bytes(allOldEntries, jsonOptions);

        File.WriteAllBytes(
            Path.Combine(preimagesDir, $"{baseline.Generation}.stage.preimage.json"),
            stagePreimageBytes
        );
        File.WriteAllBytes(
            Path.Combine(preimagesDir, "registry.preimage.json"),
            registryPreimageBytes
        );

        var predecessorFile = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "equipment-fixtures.predecessor.manifest.json"
        );
        File.Copy(
            predecessorFile,
            Path.Combine(preimagesDir, "previous.manifest.json"),
            overwrite: true
        );

        byte[]? stagePostimageBytes = null;
        byte[]? registryPostimageBytes = null;

        if (phase == "MetadataPrepared")
        {
            var successor = baseline with { FixtureSha256 = newHash };
            var allNewEntries = otherEntries is null
                ? new[] { successor }
                : new[] { successor }.Concat(otherEntries).ToArray();

            stagePostimageBytes = JsonSerializer.SerializeToUtf8Bytes(successor, jsonOptions);
            registryPostimageBytes = JsonSerializer.SerializeToUtf8Bytes(
                allNewEntries,
                jsonOptions
            );

            File.WriteAllBytes(
                Path.Combine(this.evidenceDir, $"{baseline.Generation}.stage.updated.json"),
                stagePostimageBytes
            );
            File.WriteAllBytes(
                Path.Combine(this.evidenceDir, "registry.updated.json"),
                registryPostimageBytes
            );
        }

        var marker = new EquipmentFixtureRecoveryRecord(
            Generation: baseline.Generation,
            DatabaseName: baseline.DatabaseName,
            DatabaseOid: baseline.DatabaseOid,
            ReaderRoleName: baseline.ReaderRoleName,
            ReaderRoleOid: baseline.ReaderRoleOid,
            ServerIdentity: baseline.ServerIdentity,
            OwnershipNonce: baseline.OwnershipNonce,
            PreviousFixtureSha256: baseline.FixtureSha256,
            NewFixtureSha256: newHash,
            OriginalReaderCanLogin: true,
            Stage: phase,
            CreatedAtUtc: baseline.CreatedAtUtc.AddHours(1),
            EvidenceDirectory: this.evidenceDir,
            StagePreimageHash: ComputeSha256(stagePreimageBytes),
            RegistryPreimageHash: ComputeSha256(registryPreimageBytes),
            StagePostimageHash: stagePostimageBytes is null
                ? null
                : ComputeSha256(stagePostimageBytes),
            RegistryPostimageHash: registryPostimageBytes is null
                ? null
                : ComputeSha256(registryPostimageBytes)
        );

        var markerPath = Path.Combine(
            this.registryDir,
            $"{baseline.Generation}.equipment-recovery.marker"
        );
        File.WriteAllBytes(markerPath, JsonSerializer.SerializeToUtf8Bytes(marker, jsonOptions));
    }

    private static string ComputeSha256(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
}
