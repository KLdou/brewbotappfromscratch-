using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureRecoveryEvidenceTests : IDisposable
{
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private const string generation = "3569b40545ab702eed6149f26a7fb217";
    private const string oldHash =
        "96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9";
    private const string newHash =
        "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8";
    private readonly string testDirectory;
    private readonly string registryDirectory;
    private readonly string evidenceDirectory;
    private readonly EquipmentFixtureMetadataStore store = new();

    public EquipmentFixtureRecoveryEvidenceTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            root is not null
            && !File.Exists(Path.Combine(root.FullName, "server", "BrewBotApp.slnx"))
        )
        {
            root = root.Parent;
        }
        if (root is null)
        {
            throw new InvalidOperationException("Repository root missing.");
        }
        this.testDirectory = Path.Combine(
            root.FullName,
            ".artifacts",
            "scratch",
            "codex-recovery-" + Guid.NewGuid().ToString("N")
        );
        this.registryDirectory = Path.Combine(this.testDirectory, "registry");
        this.evidenceDirectory = Path.Combine(this.testDirectory, "evidence");
        Directory.CreateDirectory(this.registryDirectory);
        Directory.CreateDirectory(Path.Combine(this.evidenceDirectory, "preimages"));
    }

    public void Dispose()
    {
        // Unique, repository-owned test scratch only. Cleanup failure fails the test.
        Directory.Delete(this.testDirectory, recursive: true);
    }

    [Fact]
    public async Task Transition_has_durable_successor_bytes_and_marker_before_central_replace_can_fail()
    {
        var baseline = this.PrepareFiles(stageNew: false, registryNew: false, prepared: false);
        // Windows sharing denies rename/delete of the central registry, after the stage replacement.
        using (
            var heldRegistry = new FileStream(
                this.RegistryPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read
            )
        )
        {
            var failure = await Record.ExceptionAsync(() =>
                this.store.TransitionAsync(
                    this.registryDirectory,
                    baseline,
                    newHash,
                    this.evidenceDirectory
                )
            );
            Assert.IsAssignableFrom<IOException>(failure);
        }

        Assert.Equal(newHash, this.ReadEntry(this.StagePath).FixtureSha256);
        var stagePostimage = Path.Combine(
            this.evidenceDirectory,
            generation + ".stage.updated.json"
        );
        var registryPostimage = Path.Combine(this.evidenceDirectory, "registry.updated.json");
        Assert.True(
            File.Exists(stagePostimage),
            "Successor stage snapshot must predate the first replacement."
        );
        Assert.True(
            File.Exists(registryPostimage),
            "Successor central snapshot must survive a stage-only crash."
        );
        Assert.Equal(File.ReadAllBytes(this.StagePath), File.ReadAllBytes(stagePostimage));
        var marker = this.ReadMarker();
        Assert.Equal("MetadataPrepared", marker.Stage);
        Assert.Equal(Sha(File.ReadAllBytes(stagePostimage)), marker.StagePostimageHash);
        Assert.Equal(Sha(File.ReadAllBytes(registryPostimage)), marker.RegistryPostimageHash);
    }

    [Theory]
    [InlineData("missing-stage-preimage")]
    [InlineData("missing-registry-preimage")]
    [InlineData("corrupt-stage-preimage")]
    [InlineData("corrupt-registry-preimage")]
    [InlineData("missing-stage-postimage")]
    [InlineData("missing-registry-postimage")]
    [InlineData("corrupt-stage-postimage")]
    [InlineData("corrupt-registry-postimage")]
    [InlineData("missing-predecessor-manifest")]
    [InlineData("corrupt-predecessor-manifest")]
    [InlineData("missing-marker")]
    [InlineData("wrong-evidence-reference")]
    [InlineData("wrong-preimage-hash")]
    [InlineData("wrong-postimage-hash")]
    public async Task Recovery_refuses_unverifiable_saved_evidence_without_changing_live_metadata(
        string defect
    )
    {
        var baseline = this.PrepareFiles(stageNew: true, registryNew: false, prepared: true);
        var marker = this.ReadMarker();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["stage-preimage"] = Path.Combine(
                this.evidenceDirectory,
                "preimages",
                generation + ".stage.preimage.json"
            ),
            ["registry-preimage"] = Path.Combine(
                this.evidenceDirectory,
                "preimages",
                "registry.preimage.json"
            ),
            ["stage-postimage"] = Path.Combine(
                this.evidenceDirectory,
                generation + ".stage.updated.json"
            ),
            ["registry-postimage"] = Path.Combine(this.evidenceDirectory, "registry.updated.json"),
            ["predecessor-manifest"] = Path.Combine(
                this.evidenceDirectory,
                "preimages",
                "previous.manifest.json"
            ),
            ["marker"] = this.MarkerPath,
        };
        if (defect.StartsWith("missing-", StringComparison.Ordinal))
        {
            File.Delete(paths[defect["missing-".Length..]]);
        }
        else if (defect.StartsWith("corrupt-", StringComparison.Ordinal))
        {
            File.AppendAllText(paths[defect["corrupt-".Length..]], "tampered");
        }
        else
        {
            marker = defect switch
            {
                "wrong-evidence-reference" => marker with
                {
                    EvidenceDirectory = Path.Combine(this.testDirectory, "not-the-archive"),
                },
                "wrong-preimage-hash" => marker with { RegistryPreimageHash = new string('0', 64) },
                "wrong-postimage-hash" => marker with { StagePostimageHash = new string('0', 64) },
                _ => throw new ArgumentOutOfRangeException(nameof(defect)),
            };
            this.WriteJson(this.MarkerPath, marker);
        }

        await this.AssertRecoveryRefusesWithoutWritesAsync(baseline);
    }

    [Fact]
    public async Task Recovery_rejects_drift_in_an_unrelated_generation_against_saved_registry_bytes()
    {
        var baseline = this.PrepareFiles(stageNew: true, registryNew: false, prepared: true);
        var entries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(this.RegistryPath),
            jsonOptions
        )!;
        entries[1] = entries[1] with { CreatedAtUtc = entries[1].CreatedAtUtc.AddHours(1) };
        this.WriteJson(this.RegistryPath, entries);

        await this.AssertRecoveryRefusesWithoutWritesAsync(baseline);
    }

    [Fact]
    public async Task Recovery_rejects_jointly_altered_target_timestamps_against_saved_bytes()
    {
        var baseline = this.PrepareFiles(stageNew: true, registryNew: false, prepared: true);
        var changed = baseline.CreatedAtUtc.AddHours(1);
        this.WriteJson(
            this.StagePath,
            this.ReadEntry(this.StagePath) with
            {
                CreatedAtUtc = changed,
            }
        );
        var entries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(this.RegistryPath),
            jsonOptions
        )!;
        entries[0] = entries[0] with { CreatedAtUtc = changed };
        this.WriteJson(this.RegistryPath, entries);

        // Current files agree; only saved baseline proves that their immutable fields were changed.
        await this.AssertRecoveryRefusesWithoutWritesAsync(
            baseline with
            {
                CreatedAtUtc = changed,
            }
        );
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task Recovery_finishes_only_exact_saved_transition_and_preserves_all_other_bytes(
        bool stageNew,
        bool registryNew,
        bool expectedChanged
    )
    {
        var baseline = this.PrepareFiles(stageNew, registryNew, prepared: true);
        var expectedStage = File.ReadAllBytes(
            Path.Combine(this.evidenceDirectory, generation + ".stage.updated.json")
        );
        var expectedRegistry = File.ReadAllBytes(
            Path.Combine(this.evidenceDirectory, "registry.updated.json")
        );
        var evidenceBefore = this.CaptureEvidence();

        var changed = await this.store.RecoverInterruptedTransitionAsync(
            this.registryDirectory,
            baseline,
            newHash,
            this.evidenceDirectory
        );

        Assert.Equal(expectedChanged, changed);
        Assert.Equal(expectedStage, File.ReadAllBytes(this.StagePath));
        Assert.Equal(expectedRegistry, File.ReadAllBytes(this.RegistryPath));
        this.AssertEvidenceUnchanged(evidenceBefore);
    }

    [Fact]
    public async Task Transition_refuses_conflicting_preexisting_archive_without_overwriting_it()
    {
        var baseline = this.PrepareFiles(stageNew: false, registryNew: false, prepared: false);
        var archivePath = Path.Combine(
            this.evidenceDirectory,
            "preimages",
            "registry.preimage.json"
        );
        File.AppendAllText(archivePath, "conflicting prior run");
        var stageBefore = File.ReadAllBytes(this.StagePath);
        var registryBefore = File.ReadAllBytes(this.RegistryPath);
        var evidenceBefore = this.CaptureEvidence();

        var failure = await Record.ExceptionAsync(() =>
            this.store.TransitionAsync(
                this.registryDirectory,
                baseline,
                newHash,
                this.evidenceDirectory
            )
        );

        Assert.NotNull(failure);
        Assert.Equal(stageBefore, File.ReadAllBytes(this.StagePath));
        Assert.Equal(registryBefore, File.ReadAllBytes(this.RegistryPath));
        this.AssertEvidenceUnchanged(evidenceBefore);
    }

    private async Task AssertRecoveryRefusesWithoutWritesAsync(ReadDatabaseRegistryEntry baseline)
    {
        var stageBefore = File.ReadAllBytes(this.StagePath);
        var registryBefore = File.ReadAllBytes(this.RegistryPath);
        var markerBefore = File.Exists(this.MarkerPath) ? File.ReadAllBytes(this.MarkerPath) : null;
        var evidenceBefore = this.CaptureEvidence();

        var failure = await Record.ExceptionAsync(() =>
            this.store.RecoverInterruptedTransitionAsync(
                this.registryDirectory,
                baseline,
                newHash,
                this.evidenceDirectory
            )
        );

        Assert.NotNull(failure);
        Assert.Equal(stageBefore, File.ReadAllBytes(this.StagePath));
        Assert.Equal(registryBefore, File.ReadAllBytes(this.RegistryPath));
        Assert.Equal(
            markerBefore,
            File.Exists(this.MarkerPath) ? File.ReadAllBytes(this.MarkerPath) : null
        );
        this.AssertEvidenceUnchanged(evidenceBefore);
    }

    private Dictionary<string, byte[]> CaptureEvidence() =>
        Directory
            .GetFiles(this.evidenceDirectory, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes, StringComparer.Ordinal);

    private void AssertEvidenceUnchanged(Dictionary<string, byte[]> before)
    {
        foreach (var pair in before)
        {
            Assert.True(File.Exists(pair.Key), "Archived evidence must remain available.");
            Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));
        }
    }

    private ReadDatabaseRegistryEntry PrepareFiles(bool stageNew, bool registryNew, bool prepared)
    {
        var baseline = new ReadDatabaseRegistryEntry(
            generation,
            "bbget_" + generation,
            11111,
            "bbgetr_" + generation,
            22222,
            "controlled-test-server",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            "Ready",
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            oldHash,
            new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero)
        );
        var other = baseline with
        {
            Generation = new string('a', 32),
            DatabaseName = "bbget_" + new string('a', 32),
            DatabaseOid = 33333,
            ReaderRoleName = "bbgetr_" + new string('a', 32),
            ReaderRoleOid = 44444,
        };
        var successor = baseline with { FixtureSha256 = newHash };
        var oldStageBytes = JsonSerializer.SerializeToUtf8Bytes(baseline, jsonOptions);
        var oldRegistryBytes = JsonSerializer.SerializeToUtf8Bytes(
            new[] { baseline, other },
            jsonOptions
        );
        var newStageBytes = JsonSerializer.SerializeToUtf8Bytes(successor, jsonOptions);
        var newRegistryBytes = JsonSerializer.SerializeToUtf8Bytes(
            new[] { successor, other },
            jsonOptions
        );
        File.WriteAllBytes(this.StagePath, stageNew ? newStageBytes : oldStageBytes);
        File.WriteAllBytes(this.RegistryPath, registryNew ? newRegistryBytes : oldRegistryBytes);
        File.WriteAllBytes(
            Path.Combine(this.evidenceDirectory, "preimages", generation + ".stage.preimage.json"),
            oldStageBytes
        );
        File.WriteAllBytes(
            Path.Combine(this.evidenceDirectory, "preimages", "registry.preimage.json"),
            oldRegistryBytes
        );
        File.Copy(
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "equipment-fixtures.predecessor.manifest.json"
            ),
            Path.Combine(this.evidenceDirectory, "preimages", "previous.manifest.json")
        );
        if (prepared)
        {
            File.WriteAllBytes(
                Path.Combine(this.evidenceDirectory, generation + ".stage.updated.json"),
                newStageBytes
            );
            File.WriteAllBytes(
                Path.Combine(this.evidenceDirectory, "registry.updated.json"),
                newRegistryBytes
            );
        }
        this.WriteJson(
            this.MarkerPath,
            new EquipmentFixtureRecoveryRecord(
                baseline.Generation,
                baseline.DatabaseName,
                baseline.DatabaseOid,
                baseline.ReaderRoleName,
                baseline.ReaderRoleOid,
                baseline.ServerIdentity,
                baseline.OwnershipNonce,
                oldHash,
                newHash,
                true,
                prepared ? "MetadataPrepared" : "DbCommitted",
                baseline.CreatedAtUtc,
                EvidenceDirectory: this.evidenceDirectory,
                StagePreimageHash: Sha(oldStageBytes),
                RegistryPreimageHash: Sha(oldRegistryBytes),
                StagePostimageHash: prepared ? Sha(newStageBytes) : null,
                RegistryPostimageHash: prepared ? Sha(newRegistryBytes) : null
            )
        );
        return baseline;
    }

    private string StagePath => Path.Combine(this.registryDirectory, generation + ".stage.json");
    private string RegistryPath => Path.Combine(this.registryDirectory, "registry.json");
    private string MarkerPath =>
        Path.Combine(this.registryDirectory, generation + ".equipment-recovery.marker");

    private ReadDatabaseRegistryEntry ReadEntry(string path) =>
        JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(File.ReadAllText(path), jsonOptions)!;

    private EquipmentFixtureRecoveryRecord ReadMarker() =>
        JsonSerializer.Deserialize<EquipmentFixtureRecoveryRecord>(
            File.ReadAllText(this.MarkerPath),
            jsonOptions
        )!;

    private void WriteJson<T>(string path, T value) =>
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, jsonOptions));

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
