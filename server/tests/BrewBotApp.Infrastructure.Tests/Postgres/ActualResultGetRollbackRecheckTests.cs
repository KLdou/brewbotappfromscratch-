using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetRollbackRecheckTests : IDisposable
{
    private const string serverA = "7400000000000000001";
    private const string oldGen = "11111111111111111111111111111111";
    private const string newGen = "22222222222222222222222222222222";
    private const string thirdGen = "33333333333333333333333333333333";
    private const string oldNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string newNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string thirdNonce = "cccccccccccccccccccccccccccccccccccccccccccccccc";

    private static readonly Lazy<ReadDatabaseManifest> cachedOldManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedNewManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest
    );

    private readonly string tempRoot;
    private readonly ActualResultGetPaths paths;

    public ActualResultGetRollbackRecheckTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-rollback-recheck-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(this.tempRoot);
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "");
        this.paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            try
            {
                Directory.Delete(this.tempRoot, true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    [Fact]
    public async Task Interrupted_rollback_A_equals_R_fails_when_B_is_deleted_during_async_A_validation_and_preserves_files_and_marker()
    {
        var (oldBytes, _, initialMarkerBytes) = this.SeedInterruptedRollbackVerifyingA();
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (generation, callNumber) =>
            {
                if (generation == oldGen && callNumber == 2)
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(initialMarkerBytes, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Fact]
    public async Task Interrupted_rollback_A_equals_R_fails_when_B_is_modified_during_async_A_validation_and_preserves_files_and_marker()
    {
        var (oldBytes, _, initialMarkerBytes) = this.SeedInterruptedRollbackVerifyingA();
        var modifiedBBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (generation, callNumber) =>
            {
                if (generation == oldGen && callNumber == 2)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, modifiedBBytes);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(modifiedBBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(initialMarkerBytes, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Theory]
    [InlineData("modified")]
    [InlineData("corrupted")]
    [InlineData("deleted")]
    [InlineData("whitespace")]
    public async Task Interrupted_rollback_A_equals_R_fails_when_marker_drifts_during_async_A_validation_without_clearing_marker(
        string driftMode
    )
    {
        var (oldBytes, newBytes, _) = this.SeedInterruptedRollbackVerifyingA();
        byte[]? driftedMarkerBytes = null;
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (generation, callNumber) =>
            {
                if (generation != oldGen || callNumber != 2)
                {
                    return;
                }

                if (driftMode == "modified")
                {
                    var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
                    var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
                    ActualResultGetRecovery.Save(
                        this.paths.RecoveryStatePath,
                        new ActualResultGetRecoveryState(
                            ActualResultGetCommands.SelectCommand,
                            ActualResultGetRecovery.PhaseRollbackReplacingA,
                            newSha,
                            newSha,
                            oldSha,
                            oldGen,
                            newGen,
                            DateTimeOffset.UtcNow.AddMinutes(1)
                        )
                    );
                    driftedMarkerBytes = File.ReadAllBytes(this.paths.RecoveryStatePath);
                }
                else if (driftMode == "corrupted")
                {
                    driftedMarkerBytes = Encoding.UTF8.GetBytes("{corrupt-json");
                    File.WriteAllBytes(this.paths.RecoveryStatePath, driftedMarkerBytes);
                }
                else if (driftMode == "deleted")
                {
                    File.Delete(this.paths.RecoveryStatePath);
                }
                else if (driftMode == "whitespace")
                {
                    driftedMarkerBytes =
                    [
                        .. File.ReadAllBytes(this.paths.RecoveryStatePath),
                        (byte)' ',
                    ];
                    File.WriteAllBytes(this.paths.RecoveryStatePath, driftedMarkerBytes);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        var expectedFailureKind =
            driftMode == "corrupted" ? "CorruptRecoveryState" : "UnresolvedRecoveryState";
        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        if (driftMode == "deleted")
        {
            Assert.False(File.Exists(this.paths.RecoveryStatePath));
        }
        else
        {
            Assert.True(File.Exists(this.paths.RecoveryStatePath));
            Assert.Equal(driftedMarkerBytes, File.ReadAllBytes(this.paths.RecoveryStatePath));
        }

        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Theory]
    [InlineData("b_not_ready")]
    [InlineData("unfinished_stage")]
    [InlineData("b_missing")]
    public async Task Interrupted_rollback_A_equals_R_fails_when_registry_drifts_during_async_A_validation_and_preserves_marker(
        string driftMode
    )
    {
        var (oldBytes, newBytes, initialMarkerBytes) = this.SeedInterruptedRollbackVerifyingA();
        var newManifest = cachedNewManifest.Value;
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (generation, callNumber) =>
            {
                if (generation != oldGen || callNumber != 2)
                {
                    return;
                }

                if (driftMode == "b_not_ready")
                {
                    var stagePath = Path.Combine(
                        this.paths.RegistryDirectory,
                        $"{newGen}.stage.json"
                    );
                    if (File.Exists(stagePath))
                    {
                        File.Delete(stagePath);
                    }

                    var oldEntry = ReadDatabaseRegistry.FindEntry(
                        this.paths.RegistryDirectory,
                        oldGen
                    )!;
                    var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
                    if (File.Exists(registryPath))
                    {
                        File.Delete(registryPath);
                    }

                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, oldEntry);
                    ReadDatabaseRegistry.SaveEntry(
                        this.paths.RegistryDirectory,
                        new ReadDatabaseRegistryEntry(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            serverA,
                            newNonce,
                            "Failed",
                            newManifest.SchemaSha256,
                            newManifest.FixtureSha256,
                            DateTimeOffset.UtcNow
                        )
                    );
                }
                else if (driftMode == "unfinished_stage")
                {
                    ReadDatabaseRegistry.SaveEntry(
                        this.paths.RegistryDirectory,
                        new ReadDatabaseRegistryEntry(
                            thirdGen,
                            $"bbget_{thirdGen}",
                            103,
                            $"bbgetr_{thirdGen}",
                            203,
                            serverA,
                            thirdNonce,
                            "AclConfigured",
                            newManifest.SchemaSha256,
                            newManifest.FixtureSha256,
                            DateTimeOffset.UtcNow
                        )
                    );
                }
                else if (driftMode == "b_missing")
                {
                    var stagePath = Path.Combine(
                        this.paths.RegistryDirectory,
                        $"{newGen}.stage.json"
                    );
                    if (File.Exists(stagePath))
                    {
                        File.Delete(stagePath);
                    }

                    var oldEntry = ReadDatabaseRegistry.FindEntry(
                        this.paths.RegistryDirectory,
                        oldGen
                    )!;
                    var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
                    if (File.Exists(registryPath))
                    {
                        File.Delete(registryPath);
                    }

                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, oldEntry);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        var expectedFailureKind = driftMode switch
        {
            "b_not_ready" => "RegistryEntryNotReady",
            "unfinished_stage" => "UnfinishedRegistryStage",
            "b_missing" => "RegistryEntryMissing",
            _ => throw new ArgumentOutOfRangeException(nameof(driftMode)),
        };
        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(initialMarkerBytes, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Fact]
    public async Task Interrupted_rollback_A_equals_R_succeeds_and_clears_marker_when_evidence_is_unchanged_without_live_B_validation()
    {
        var (oldBytes, newBytes, _) = this.SeedInterruptedRollbackVerifyingA();
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            ThrowIfValidatedGeneration = newGen,
        };
        var selection = this.CreateSelection(reader);

        var result = await selection.RollbackAsync();

        Assert.Equal(ActualResultGetCommands.RollbackSubcommand, result.Action);
        Assert.Equal(oldGen, result.ActiveGeneration);
        Assert.Equal(oldGen, result.BackupGeneration);
        Assert.True(result.AlreadyInDesiredState);
        Assert.False(result.TargetBAvailabilityVerified);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Fact]
    public async Task No_marker_idempotent_rollback_A_equals_R_succeeds_when_B_is_absent_and_never_validates_B()
    {
        var oldBytes = this.SeedOldOnlyAEqualsR();
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            ThrowIfValidatedGeneration = newGen,
        };
        var selection = this.CreateSelection(reader);

        var result = await selection.RollbackAsync();

        Assert.Equal(ActualResultGetCommands.RollbackSubcommand, result.Action);
        Assert.Equal(oldGen, result.ActiveGeneration);
        Assert.Equal(oldGen, result.BackupGeneration);
        Assert.True(result.AlreadyInDesiredState);
        Assert.False(result.TargetBAvailabilityVerified);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    [Fact]
    public async Task No_marker_idempotent_rollback_A_equals_R_fails_and_never_clears_newly_appeared_marker()
    {
        var oldBytes = this.SeedOldOnlyAEqualsR();
        byte[]? appearedMarkerBytes = null;
        var reader = new RecordingFakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (generation, callNumber) =>
            {
                if (generation == oldGen && callNumber == 2)
                {
                    ActualResultGetRecovery.Save(
                        this.paths.RecoveryStatePath,
                        new ActualResultGetRecoveryState(
                            ActualResultGetCommands.PrepareCommand,
                            ActualResultGetRecovery.PhasePrepareReadyUnpublished,
                            ActualResultGetGuard.ComputeBytesSha256(oldBytes),
                            null,
                            null,
                            oldGen,
                            newGen,
                            DateTimeOffset.UtcNow
                        )
                    );
                    appearedMarkerBytes = File.ReadAllBytes(this.paths.RecoveryStatePath);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(appearedMarkerBytes, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.DoesNotContain(newGen, reader.ValidatedGenerations);
    }

    private ActualResultGetSelection CreateSelection(IActualResultGetReader reader) =>
        new(
            this.paths,
            reader,
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2)
        );

    private byte[] SeedOldOnlyAEqualsR()
    {
        var oldManifest = cachedOldManifest.Value;
        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                oldGen,
                $"bbget_{oldGen}",
                101,
                $"bbgetr_{oldGen}",
                201,
                serverA,
                oldNonce,
                "Ready",
                oldManifest.SchemaSha256,
                oldManifest.FixtureSha256,
                DateTimeOffset.UtcNow.AddDays(-1)
            )
        );

        var oldBytes = FormatSettingsBytes(
            oldGen,
            101,
            201,
            serverA,
            oldNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, oldBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);
        return oldBytes;
    }

    private (
        byte[] OldBytes,
        byte[] NewBytes,
        byte[] MarkerBytes
    ) SeedInterruptedRollbackVerifyingA()
    {
        var oldBytes = this.SeedOldOnlyAEqualsR();
        var newManifest = cachedNewManifest.Value;
        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                newGen,
                $"bbget_{newGen}",
                102,
                $"bbgetr_{newGen}",
                202,
                serverA,
                newNonce,
                "Ready",
                newManifest.SchemaSha256,
                newManifest.FixtureSha256,
                DateTimeOffset.UtcNow
            )
        );

        var newBytes = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(this.paths.TargetSettingsPathB, newBytes);

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                ActualResultGetRecovery.PhaseRollbackVerifyingA,
                newSha,
                newSha,
                oldSha,
                oldGen,
                newGen,
                DateTimeOffset.UtcNow
            )
        );
        var markerBytes = File.ReadAllBytes(this.paths.RecoveryStatePath);
        return (oldBytes, newBytes, markerBytes);
    }

    private static byte[] FormatSettingsBytes(
        string generation,
        uint dbOid,
        uint roleOid,
        string serverIdentity,
        string nonce,
        string profileId
    )
    {
        var content =
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=bbget_{generation};Username=bbgetr_{generation};Password=synthetic_pass\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{dbOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{nonce}\"\n"
            + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n";
        return new UTF8Encoding(false).GetBytes(content);
    }

    private sealed class RecordingFakeReader(string registryDirectory) : IActualResultGetReader
    {
        private readonly string registryDirectory = registryDirectory;
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

        public List<string> ValidatedGenerations { get; } = [];

        public string? ThrowIfValidatedGeneration { get; set; }

        public Action<string, int>? OnValidateCall { get; set; }

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            _ = cancellationToken;
            this.ValidatedGenerations.Add(settings.Generation);
            this.counts[settings.Generation] = this.counts.TryGetValue(
                settings.Generation,
                out var current
            )
                ? current + 1
                : 1;

            if (
                string.Equals(
                    this.ThrowIfValidatedGeneration,
                    settings.Generation,
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidOperationException(
                    $"Live validation of generation {settings.Generation} should not occur."
                );
            }

            this.OnValidateCall?.Invoke(settings.Generation, this.counts[settings.Generation]);

            var entry =
                ReadDatabaseRegistry.FindEntry(this.registryDirectory, settings.Generation)
                ?? throw new InvalidOperationException("Missing registry entry.");

            return Task.FromResult(
                new ReadDatabaseIdentity(
                    entry.Generation,
                    entry.DatabaseName,
                    entry.DatabaseOid,
                    entry.ReaderRoleName,
                    entry.ReaderRoleOid,
                    entry.ServerIdentity,
                    entry.OwnershipNonce,
                    expectedManifest.SchemaSha256,
                    expectedManifest.FixtureSha256
                )
            );
        }
    }
}
