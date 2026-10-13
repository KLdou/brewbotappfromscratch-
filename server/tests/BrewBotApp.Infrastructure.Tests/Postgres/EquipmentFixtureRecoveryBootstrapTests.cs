using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureRecoveryBootstrapTests : IDisposable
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
    private readonly string root;
    private readonly string registry;
    private readonly string evidence;
    private readonly EquipmentFixtureMetadataStore store = new();

    public EquipmentFixtureRecoveryBootstrapTests()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx"))
        )
        {
            directory = directory.Parent;
        }
        if (directory is null)
        {
            throw new InvalidOperationException("Repository root missing.");
        }
        this.root = Path.Combine(
            directory.FullName,
            ".artifacts",
            "scratch",
            "codex-bootstrap-" + Guid.NewGuid().ToString("N")
        );
        this.registry = Path.Combine(this.root, "registry");
        this.evidence = Path.Combine(this.root, "evidence");
        Directory.CreateDirectory(this.registry);
        Directory.CreateDirectory(Path.Combine(this.evidence, "preimages"));
    }

    public void Dispose() => Directory.Delete(this.root, recursive: true);

    [Theory]
    [InlineData("previous-hash")]
    [InlineData("new-hash")]
    [InlineData("database-oid")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("nonce")]
    [InlineData("database-name")]
    [InlineData("role-name")]
    [InlineData("original-nologin")]
    [InlineData("completed-marker")]
    public async Task Read_validation_rejects_marker_disagreeing_with_saved_identity_or_pinned_transition(
        string defect
    )
    {
        this.Prepare("DbCommitted");
        var marker = this.Read<EquipmentFixtureRecoveryRecord>(this.MarkerPath);
        marker = defect switch
        {
            "previous-hash" => marker with { PreviousFixtureSha256 = new string('0', 64) },
            "new-hash" => marker with { NewFixtureSha256 = new string('0', 64) },
            "database-oid" => marker with { DatabaseOid = 99999 },
            "role-oid" => marker with { ReaderRoleOid = 99999 },
            "server" => marker with { ServerIdentity = "another-server" },
            "nonce" => marker with { OwnershipNonce = new string('a', 48) },
            "database-name" => marker with { DatabaseName = "another-database" },
            "role-name" => marker with { ReaderRoleName = "another-role" },
            "original-nologin" => marker with { OriginalReaderCanLogin = false },
            "completed-marker" => marker with
            {
                CompletedAtUtc = marker.CreatedAtUtc.AddMinutes(1),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        this.Write(this.MarkerPath, marker);
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence)
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Fact]
    public async Task Rollback_completion_accepts_unchanged_validated_old_old_context()
    {
        this.Prepare("MetadataPrepared");
        var initial = await this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence);
        var completion = await this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence);

        EquipmentFixtureUpdateGuard.ValidateRollbackCompletion(initial, completion);
    }

    [Theory]
    [InlineData("stage-new")]
    [InlineData("both-new")]
    [InlineData("changed-baseline")]
    [InlineData("changed-marker-reference")]
    [InlineData("initial-already-new")]
    public async Task Rollback_completion_rejects_successor_or_changed_evidence_context(
        string defect
    )
    {
        this.Prepare("MetadataPrepared");
        var initial = await this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence);
        var completion = initial;
        switch (defect)
        {
            case "stage-new":
                completion = initial with
                {
                    StageEntry = initial.StageEntry with { FixtureSha256 = newHash },
                };
                break;
            case "both-new":
                completion = initial with
                {
                    StageEntry = initial.StageEntry with { FixtureSha256 = newHash },
                    RegistryEntry = initial.RegistryEntry with { FixtureSha256 = newHash },
                };
                break;
            case "changed-baseline":
                completion = initial with
                {
                    BaselineEntry = initial.BaselineEntry with
                    {
                        CreatedAtUtc = initial.BaselineEntry.CreatedAtUtc.AddHours(1),
                    },
                };
                break;
            case "changed-marker-reference":
                completion = initial with
                {
                    Marker = initial.Marker with { RegistryPreimageHash = new string('0', 64) },
                };
                break;
            case "initial-already-new":
                initial = initial with
                {
                    StageEntry = initial.StageEntry with { FixtureSha256 = newHash },
                };
                completion = initial;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRollbackCompletion(initial, completion)
        );
    }

    [Fact]
    public void Fresh_evidence_validation_accepts_nonexistent_path_without_creating_it()
    {
        var path = Path.Combine(this.root, "fresh-evidence");
        EquipmentFixtureUpdateGuard.ValidateFreshEvidenceDirectory(path);
        Assert.False(Directory.Exists(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fresh_evidence_validation_rejects_existing_directory_before_any_write(
        bool populated
    )
    {
        var path = Path.Combine(this.root, "prior-run-evidence");
        Directory.CreateDirectory(path);
        if (populated)
        {
            File.WriteAllText(Path.Combine(path, "prior-evidence.txt"), "must survive unchanged");
        }
        var before = this.Snapshot();

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateFreshEvidenceDirectory(path)
        );
        this.AssertUnchanged(before);
    }

    [Theory]
    [InlineData("BeforeLoginGate", false, false)]
    [InlineData("DbCommitted", false, false)]
    [InlineData("MetadataPrepared", false, false)]
    [InlineData("MetadataPrepared", true, false)]
    [InlineData("MetadataPrepared", true, true)]
    public async Task Read_validation_returns_saved_baseline_without_touching_files(
        string phase,
        bool stageNew,
        bool registryNew
    )
    {
        this.Prepare(phase, stageNew, registryNew);
        var before = this.Snapshot();

        var validated = await this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence);

        Assert.NotNull(validated);
        Assert.Equal(oldHash, validated.BaselineEntry.FixtureSha256);
        Assert.Equal(
            new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero),
            validated.BaselineEntry.CreatedAtUtc
        );
        Assert.NotEqual(validated.Marker.CreatedAtUtc, validated.BaselineEntry.CreatedAtUtc);
        Assert.Equal(phase, validated.Marker.Stage);
        Assert.Equal(stageNew ? newHash : oldHash, validated.StageEntry.FixtureSha256);
        Assert.Equal(registryNew ? newHash : oldHash, validated.RegistryEntry.FixtureSha256);
        this.AssertUnchanged(before);
    }

    [Theory]
    [InlineData("missing-marker")]
    [InlineData("missing-stage-preimage")]
    [InlineData("missing-registry-preimage")]
    [InlineData("missing-predecessor")]
    [InlineData("corrupt-stage-preimage")]
    [InlineData("corrupt-registry-preimage")]
    [InlineData("unrelated-generation")]
    [InlineData("joint-timestamps")]
    [InlineData("stage-whitespace")]
    [InlineData("registry-whitespace")]
    [InlineData("prepared-without-postimages")]
    [InlineData("postimage-changes-immutable-field")]
    [InlineData("another-evidence-directory")]
    public async Task Read_validation_refuses_invalid_evidence_before_any_recovery_action(
        string defect
    )
    {
        this.Prepare("MetadataPrepared");
        this.Damage(defect);
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.ReadValidatedRecoveryAsync(this.registry, this.evidence)
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Fact]
    public async Task Recovery_refuses_missing_entire_marker_and_archive_instead_of_legacy_fallback()
    {
        var baseline = this.Prepare("MetadataPrepared", stageNew: true);
        File.Delete(this.MarkerPath);
        Directory.Delete(this.evidence, recursive: true);
        Directory.CreateDirectory(this.evidence);
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.RecoverInterruptedTransitionAsync(
                this.registry,
                baseline,
                newHash,
                this.evidence
            )
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Theory]
    [InlineData("unrelated-generation")]
    [InlineData("stage-whitespace")]
    [InlineData("registry-whitespace")]
    public async Task Bootstrap_refusal_preserves_marker_and_does_not_prepare_successors(
        string defect
    )
    {
        var baseline = this.Prepare("DbCommitted");
        this.Damage(defect);
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.RecoverInterruptedTransitionAsync(
                this.registry,
                baseline,
                newHash,
                this.evidence
            )
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Theory]
    [InlineData("stage-whitespace")]
    [InlineData("registry-whitespace")]
    [InlineData("postimage-changes-immutable-field")]
    public async Task Prepared_recovery_requires_exact_old_new_images_not_deserialized_equivalence(
        string defect
    )
    {
        var baseline = this.Prepare("MetadataPrepared");
        this.Damage(defect);
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.RecoverInterruptedTransitionAsync(
                this.registry,
                baseline,
                newHash,
                this.evidence
            )
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Fact]
    public async Task Transition_refuses_marker_from_another_evidence_directory_before_writes()
    {
        var baseline = this.Prepare("DbCommitted");
        this.Damage("another-evidence-directory");
        var before = this.Snapshot();

        var failure = await Record.ExceptionAsync(() =>
            this.store.TransitionAsync(this.registry, baseline, newHash, this.evidence)
        );

        Assert.NotNull(failure);
        this.AssertUnchanged(before);
    }

    [Fact]
    public async Task Valid_DbCommitted_bootstrap_can_prepare_and_complete_after_read_only_validation()
    {
        var baseline = this.Prepare("DbCommitted");

        var changed = await this.store.RecoverInterruptedTransitionAsync(
            this.registry,
            baseline,
            newHash,
            this.evidence
        );

        Assert.True(changed);
        Assert.Equal(newHash, this.Read<ReadDatabaseRegistryEntry>(this.StagePath).FixtureSha256);
        Assert.Equal(
            newHash,
            this.Read<List<ReadDatabaseRegistryEntry>>(this.RegistryPath)[0].FixtureSha256
        );
        var marker = this.Read<EquipmentFixtureRecoveryRecord>(this.MarkerPath);
        Assert.Equal("MetadataPrepared", marker.Stage);
        Assert.Equal(Sha(File.ReadAllBytes(this.StagePostimagePath)), marker.StagePostimageHash);
        Assert.Equal(
            Sha(File.ReadAllBytes(this.RegistryPostimagePath)),
            marker.RegistryPostimageHash
        );
    }

    [Fact]
    public void Output_predecessor_preserves_exact_historical_bytes_for_maintenance()
    {
        Assert.Equal(
            "84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a",
            Sha(File.ReadAllBytes(PredecessorOutputPath))
        );
    }

    private ReadDatabaseRegistryEntry Prepare(
        string phase,
        bool stageNew = false,
        bool registryNew = false
    )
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
        var oldStage = JsonSerializer.SerializeToUtf8Bytes(baseline, jsonOptions);
        var oldRegistry = JsonSerializer.SerializeToUtf8Bytes(
            new[] { baseline, other },
            jsonOptions
        );
        var newStage = JsonSerializer.SerializeToUtf8Bytes(successor, jsonOptions);
        var newRegistry = JsonSerializer.SerializeToUtf8Bytes(
            new[] { successor, other },
            jsonOptions
        );
        File.WriteAllBytes(this.StagePath, stageNew ? newStage : oldStage);
        File.WriteAllBytes(this.RegistryPath, registryNew ? newRegistry : oldRegistry);
        File.WriteAllBytes(this.StagePreimagePath, oldStage);
        File.WriteAllBytes(this.RegistryPreimagePath, oldRegistry);
        File.Copy(PredecessorOutputPath, this.PredecessorPath);
        if (phase == "MetadataPrepared")
        {
            File.WriteAllBytes(this.StagePostimagePath, newStage);
            File.WriteAllBytes(this.RegistryPostimagePath, newRegistry);
        }
        this.Write(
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
                phase,
                baseline.CreatedAtUtc.AddHours(1),
                EvidenceDirectory: this.evidence,
                StagePreimageHash: Sha(oldStage),
                RegistryPreimageHash: Sha(oldRegistry),
                StagePostimageHash: phase == "MetadataPrepared" ? Sha(newStage) : null,
                RegistryPostimageHash: phase == "MetadataPrepared" ? Sha(newRegistry) : null
            )
        );
        return baseline;
    }

    private void Damage(string defect)
    {
        switch (defect)
        {
            case "missing-marker":
                File.Delete(this.MarkerPath);
                break;
            case "missing-stage-preimage":
                File.Delete(this.StagePreimagePath);
                break;
            case "missing-registry-preimage":
                File.Delete(this.RegistryPreimagePath);
                break;
            case "missing-predecessor":
                File.Delete(this.PredecessorPath);
                break;
            case "corrupt-stage-preimage":
                File.AppendAllText(this.StagePreimagePath, "tampered");
                break;
            case "corrupt-registry-preimage":
                File.AppendAllText(this.RegistryPreimagePath, "tampered");
                break;
            case "stage-whitespace":
                File.AppendAllText(this.StagePath, "\n");
                break;
            case "registry-whitespace":
                File.AppendAllText(this.RegistryPath, "\n");
                break;
            case "prepared-without-postimages":
                File.Delete(this.StagePostimagePath);
                File.Delete(this.RegistryPostimagePath);
                break;
            case "unrelated-generation":
                var entries = this.Read<List<ReadDatabaseRegistryEntry>>(this.RegistryPath);
                entries[1] = entries[1] with { CreatedAtUtc = entries[1].CreatedAtUtc.AddHours(1) };
                this.Write(this.RegistryPath, entries);
                break;
            case "joint-timestamps":
                var stage = this.Read<ReadDatabaseRegistryEntry>(this.StagePath);
                this.Write(
                    this.StagePath,
                    stage with
                    {
                        CreatedAtUtc = stage.CreatedAtUtc.AddHours(1),
                    }
                );
                var central = this.Read<List<ReadDatabaseRegistryEntry>>(this.RegistryPath);
                central[0] = central[0] with { CreatedAtUtc = central[0].CreatedAtUtc.AddHours(1) };
                this.Write(this.RegistryPath, central);
                break;
            case "postimage-changes-immutable-field":
                var postimage = this.Read<ReadDatabaseRegistryEntry>(this.StagePostimagePath);
                this.Write(
                    this.StagePostimagePath,
                    postimage with
                    {
                        CreatedAtUtc = postimage.CreatedAtUtc.AddHours(1),
                    }
                );
                var marker = this.Read<EquipmentFixtureRecoveryRecord>(this.MarkerPath);
                this.Write(
                    this.MarkerPath,
                    marker with
                    {
                        StagePostimageHash = Sha(File.ReadAllBytes(this.StagePostimagePath)),
                    }
                );
                break;
            case "another-evidence-directory":
                var another = Path.Combine(this.root, "another-evidence");
                Directory.CreateDirectory(another);
                var reference = this.Read<EquipmentFixtureRecoveryRecord>(this.MarkerPath);
                this.Write(this.MarkerPath, reference with { EvidenceDirectory = another });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect));
        }
    }

    private Dictionary<string, byte[]> Snapshot() =>
        Directory
            .GetFiles(this.root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes, StringComparer.Ordinal);

    private void AssertUnchanged(Dictionary<string, byte[]> before)
    {
        var after = this.Snapshot();
        Assert.Equal(
            before.Keys.Order(StringComparer.Ordinal),
            after.Keys.Order(StringComparer.Ordinal)
        );
        foreach (var pair in before)
        {
            Assert.Equal(pair.Value, after[pair.Key]);
        }
    }

    private string StagePath => Path.Combine(this.registry, generation + ".stage.json");
    private string RegistryPath => Path.Combine(this.registry, "registry.json");
    private string MarkerPath =>
        Path.Combine(this.registry, generation + ".equipment-recovery.marker");
    private string StagePreimagePath =>
        Path.Combine(this.evidence, "preimages", generation + ".stage.preimage.json");
    private string RegistryPreimagePath =>
        Path.Combine(this.evidence, "preimages", "registry.preimage.json");
    private string PredecessorPath =>
        Path.Combine(this.evidence, "preimages", "previous.manifest.json");
    private string StagePostimagePath =>
        Path.Combine(this.evidence, generation + ".stage.updated.json");
    private string RegistryPostimagePath => Path.Combine(this.evidence, "registry.updated.json");
    private static string PredecessorOutputPath =>
        Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "equipment-fixtures.predecessor.manifest.json"
        );

    private T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), jsonOptions)!;

    private void Write<T>(string path, T value) =>
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, jsonOptions));

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
