using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureRecoveryTests : IDisposable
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
    private const string baselineAggregateHash =
        "96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9";
    private const string newAggregateHash = EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256;
    private const string schemaHash = EquipmentFixtureUpdateGuard.PinnedSchemaSha256;

    public EquipmentFixtureRecoveryTests()
    {
        this.repoRoot = FindRepositoryRoot();
        var scratchParent = Path.Combine(this.repoRoot, ".artifacts", "scratch");
        Directory.CreateDirectory(scratchParent);

        this.testDir = Path.Combine(
            scratchParent,
            "recovery-tests-" + Guid.NewGuid().ToString("N")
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
        throw new InvalidOperationException("Could not locate repository root for test execution.");
    }

    [Fact]
    public void ValidatePreviousManifest_accepts_tracked_predecessor_manifest_from_output()
    {
        // 1. Load tracked predecessor from output directory (not ignored .artifacts)
        var predecessorManifest = ReadDatabaseManifest.LoadPredecessor();
        var expectedManifest = ReadDatabaseManifest.LoadDefault();

        Assert.Equal(13, predecessorManifest.Tables.Count);
        Assert.Equal(16, expectedManifest.Tables.Count);
        Assert.Equal(baselineAggregateHash, predecessorManifest.FixtureSha256);
        Assert.Equal(newAggregateHash, expectedManifest.FixtureSha256);

        // Recompute aggregate to prove exact calculation
        Assert.Equal(
            baselineAggregateHash,
            ReadDatabaseManifest.ComputeFixtureSha256(predecessorManifest.Tables)
        );
        Assert.Equal(
            newAggregateHash,
            ReadDatabaseManifest.ComputeFixtureSha256(expectedManifest.Tables)
        );

        // Prove exact predecessor/successor table set difference is exactly 3 tables
        var baselineNames = predecessorManifest
            .Tables.Select(t => t.TableName)
            .ToHashSet(StringComparer.Ordinal);
        var expectedNames = expectedManifest
            .Tables.Select(t => t.TableName)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Subset(expectedNames, baselineNames);
        Assert.Equal(3, expectedNames.Count - baselineNames.Count);
        Assert.Contains("equipment", expectedNames);
        Assert.Contains("equipment_power", expectedNames);
        Assert.Contains("measurement_device", expectedNames);

        // Guard validation must succeed
        EquipmentFixtureUpdateGuard.ValidatePreviousManifest(predecessorManifest, expectedManifest);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_corrupted_aggregate_in_predecessor()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var corruptedPredecessor = predecessor with { FixtureSha256 = new string('0', 64) };
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains(
            "does not match authorized baseline",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_wrong_schema()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var corruptedPredecessor = predecessor with { SchemaSha256 = new string('a', 64) };
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains("schema", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_wrong_migrations()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var corruptedPredecessor = predecessor with
        {
            Migrations = ["20261001000000_WrongMigration"],
        };
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains("migration", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_wrong_table_counts()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var corruptedPredecessor = predecessor with
        {
            Tables = predecessor.Tables.Take(12).ToList(),
        };
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains(
            "must contain exactly 13 tables",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_non_subset_table_set()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var badTables = predecessor
            .Tables.Select(t =>
                t.TableName == "beer_style" ? t with { TableName = "unknown_table" } : t
            )
            .ToList();
        var corruptedPredecessor = predecessor with
        {
            Tables = badTables,
            FixtureSha256 = baselineAggregateHash,
        };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains("subset", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_table_row_count_mismatch()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var badTables = predecessor
            .Tables.Select(t => t.TableName == "app_user" ? t with { RowCount = 999 } : t)
            .ToList();
        var corruptedPredecessor = predecessor with
        {
            Tables = badTables,
            FixtureSha256 = baselineAggregateHash,
        };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains("row count", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_table_content_hash_mismatch()
    {
        var predecessor = ReadDatabaseManifest.LoadPredecessor();
        var expected = ReadDatabaseManifest.LoadDefault();

        var badTables = predecessor
            .Tables.Select(t =>
                t.TableName == "app_user" ? t with { ContentSha256 = new string('f', 64) } : t
            )
            .ToList();
        var corruptedPredecessor = predecessor with
        {
            Tables = badTables,
            FixtureSha256 = baselineAggregateHash,
        };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(corruptedPredecessor, expected)
        );
        Assert.Contains("content hash mismatch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransitionAsync_rejects_altered_identity_on_already_current_state()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var callerEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            123,
            targetRole,
            456,
            "server-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            newAggregateHash,
            createdAt
        );

        var corruptedDiskEntry = callerEntry with { DatabaseOid = 999 };

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(corruptedDiskEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(
            regPath,
            JsonSerializer.Serialize(new[] { corruptedDiskEntry }, jsonOptions)
        );

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(
                this.registryDir,
                callerEntry,
                newAggregateHash,
                this.evidenceDir
            )
        );
        Assert.Contains("database OID", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransitionAsync_rejects_mismatched_timestamps()
    {
        var callerCreatedAt = DateTimeOffset.UtcNow;
        var diskCreatedAt = callerCreatedAt.AddHours(-1);

        var callerEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            123,
            targetRole,
            456,
            "server-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            callerCreatedAt
        );

        var diskEntry = callerEntry with { CreatedAtUtc = diskCreatedAt };

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(diskEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { diskEntry }, jsonOptions));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(
                this.registryDir,
                callerEntry,
                newAggregateHash,
                this.evidenceDir
            )
        );
        Assert.Contains("created at UTC", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransitionAsync_rejects_non_null_cleaned_up_at_utc()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var callerEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            123,
            targetRole,
            456,
            "server-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt
        );

        var diskEntry = callerEntry with { CleanedUpAtUtc = DateTimeOffset.UtcNow };

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(diskEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { diskEntry }, jsonOptions));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.TransitionAsync(
                this.registryDir,
                callerEntry,
                newAggregateHash,
                this.evidenceDir
            )
        );
        Assert.Contains("CleanedUpAtUtc", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Recovery_bootstrap_resolves_stage_central_hash_conflict()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var baselineEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            11111,
            targetRole,
            22222,
            "test-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt
        );

        var updatedStageEntry = baselineEntry with { FixtureSha256 = newAggregateHash };

        // Disk state after interruption: stage has new hash, registry still has old hash
        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(updatedStageEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { baselineEntry }, jsonOptions));

        // 1. Prove normal LoadEntries / FindEntry fails on the conflict
        var normalEx = Assert.Throws<InvalidOperationException>(() =>
            ReadDatabaseRegistry.FindEntry(this.registryDir, targetGen)
        );
        Assert.Contains(
            "corrupted or malformed",
            normalEx.Message,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.NotNull(normalEx.InnerException);
        Assert.Contains(
            "conflicting immutable generation identity",
            normalEx.InnerException.Message,
            StringComparison.OrdinalIgnoreCase
        );

        // 2. Recovery bootstrap using verified baseline entry restores consistency
        this.SetupEvidence(baselineEntry, phase: "MetadataPrepared");
        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            baselineEntry,
            newAggregateHash,
            this.evidenceDir
        );
        Assert.True(recovered);

        // 3. Prove FindEntry now succeeds on the repaired registry
        var repairedEntry = ReadDatabaseRegistry.FindEntry(this.registryDir, targetGen);
        Assert.NotNull(repairedEntry);
        Assert.Equal(newAggregateHash, repairedEntry.FixtureSha256);
        Assert.Equal(baselineEntry.DatabaseOid, repairedEntry.DatabaseOid);
    }

    [Fact]
    public async Task Recovery_handles_old_old_interruption_transitioning_both()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var baselineEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            11111,
            targetRole,
            22222,
            "test-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt
        );

        // Both stage and registry have old hash (interrupted after DB commit before metadata writes)
        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(baselineEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { baselineEntry }, jsonOptions));

        this.SetupEvidence(baselineEntry, phase: "DbCommitted");
        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            baselineEntry,
            newAggregateHash,
            this.evidenceDir
        );
        Assert.True(recovered);

        var repairedEntry = ReadDatabaseRegistry.FindEntry(this.registryDir, targetGen);
        Assert.NotNull(repairedEntry);
        Assert.Equal(newAggregateHash, repairedEntry.FixtureSha256);
    }

    [Fact]
    public async Task Recovery_handles_new_new_as_already_current()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var completedEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            11111,
            targetRole,
            22222,
            "test-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            newAggregateHash,
            createdAt
        );

        var baselineEntry = completedEntry with { FixtureSha256 = baselineAggregateHash };

        // Both stage and registry already have new hash
        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(completedEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { completedEntry }, jsonOptions));

        this.SetupEvidence(baselineEntry, phase: "MetadataPrepared");
        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            baselineEntry,
            newAggregateHash,
            this.evidenceDir
        );
        Assert.False(recovered); // Already current
    }

    [Fact]
    public async Task Recovery_rejects_illegal_stage_old_central_new()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var baselineEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            11111,
            targetRole,
            22222,
            "test-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt
        );
        var newEntry = baselineEntry with { FixtureSha256 = newAggregateHash };

        // Stage is old, but registry is new (impossible normal progression)
        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(baselineEntry, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(regPath, JsonSerializer.Serialize(new[] { newEntry }, jsonOptions));

        this.SetupEvidence(baselineEntry, phase: "MetadataPrepared");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            this.store.RecoverInterruptedTransitionAsync(
                this.registryDir,
                baselineEntry,
                newAggregateHash,
                this.evidenceDir
            )
        );
        Assert.Contains(
            "Unexpected metadata state",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task Recovery_preserves_other_generations_in_central_registry()
    {
        var createdAt = DateTimeOffset.UtcNow;
        var baselineEntry = new ReadDatabaseRegistryEntry(
            targetGen,
            targetDb,
            11111,
            targetRole,
            22222,
            "test-server-identity",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt
        );

        var otherGeneration = new ReadDatabaseRegistryEntry(
            "othergen_1234567890abcdef1234567890abcdef",
            "bbget_other",
            33333,
            "bbgetr_other",
            44444,
            "test-server-identity",
            "fedcba9876543210fedcba9876543210fedcba9876543210",
            "Ready",
            schemaHash,
            baselineAggregateHash,
            createdAt.AddDays(-1)
        );

        var updatedStage = baselineEntry with { FixtureSha256 = newAggregateHash };

        var stagePath = Path.Combine(this.registryDir, $"{targetGen}.stage.json");
        File.WriteAllText(stagePath, JsonSerializer.Serialize(updatedStage, jsonOptions));

        var regPath = Path.Combine(this.registryDir, "registry.json");
        File.WriteAllText(
            regPath,
            JsonSerializer.Serialize(new[] { otherGeneration, baselineEntry }, jsonOptions)
        );

        this.SetupEvidence(
            baselineEntry,
            otherEntries: [otherGeneration],
            phase: "MetadataPrepared"
        );
        var recovered = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDir,
            baselineEntry,
            newAggregateHash,
            this.evidenceDir
        );
        Assert.True(recovered);

        var reloadedEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(regPath),
            jsonOptions
        );
        Assert.NotNull(reloadedEntries);
        Assert.Equal(2, reloadedEntries.Count);

        var reloadedOther = reloadedEntries.Single(e => e.Generation == otherGeneration.Generation);
        Assert.Equal(otherGeneration.DatabaseName, reloadedOther.DatabaseName);
        Assert.Equal(otherGeneration.DatabaseOid, reloadedOther.DatabaseOid);
        Assert.Equal(otherGeneration.FixtureSha256, reloadedOther.FixtureSha256);
        Assert.Equal(otherGeneration.CreatedAtUtc, reloadedOther.CreatedAtUtc);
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
            : otherEntries.Concat(new[] { baseline }).ToArray();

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
            var successor = baseline with { FixtureSha256 = newAggregateHash };
            var allNewEntries = otherEntries is null
                ? new[] { successor }
                : otherEntries.Concat(new[] { successor }).ToArray();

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
            NewFixtureSha256: newAggregateHash,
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
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
