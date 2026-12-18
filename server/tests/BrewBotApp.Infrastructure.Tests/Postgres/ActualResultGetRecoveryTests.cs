using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetRecoveryTests : IDisposable
{
    private const string serverA = "7400000000000000001";
    private const string oldGen = "11111111111111111111111111111111";
    private const string newGen = "22222222222222222222222222222222";
    private const string oldNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string newNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private readonly string tempRoot;
    private readonly ActualResultGetPaths paths;

    public ActualResultGetRecoveryTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-recovery-" + Guid.NewGuid().ToString("N")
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
    public async Task Prepare_blocks_duplicate_creation_when_previous_Ready_generation_failed_publication()
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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

        var provisioned = false;
        var reader = new SimpleFakeReader(this.paths.RegistryDirectory);
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            ActualResultGetCommands.ExecutePrepareAsync(
                this.paths,
                this.paths.AdminEnvFilePath,
                reader,
                new ActualResultGetSeed(),
                (_, _, _, _, _, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        new ReadDatabaseIdentity(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            serverA,
                            newNonce,
                            newManifest.SchemaSha256,
                            newManifest.FixtureSha256
                        )
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
        var preservedReady = ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, newGen);
        Assert.NotNull(preservedReady);
        Assert.Equal("Ready", preservedReady!.Stage);
    }

    [Fact]
    public async Task Prepare_is_idempotent_when_valid_Ready_B_already_exists_and_does_not_create_duplicate()
    {
        this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(
            this.paths.TargetSettingsPathB,
            FormatSettingsBytes(
                newGen,
                102,
                202,
                serverA,
                newNonce,
                ActualResultGetSnapshot.TargetProfileId
            )
        );

        var provisioned = false;
        var reader = new SimpleFakeReader(this.paths.RegistryDirectory);
        var result = await ActualResultGetCommands.ExecutePrepareAsync(
            this.paths,
            this.paths.AdminEnvFilePath,
            reader,
            new ActualResultGetSeed(),
            (_, _, _, _, _, _) =>
            {
                provisioned = true;
                throw new InvalidOperationException("Should not provision duplicate.");
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
        );

        Assert.False(provisioned);
        Assert.True(result.ReusedExisting);
        Assert.Equal(newGen, result.Generation);
    }

    [Fact]
    public async Task Interrupted_activate_after_backup_saved_can_safely_continue_and_complete()
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                ActualResultGetRecovery.PhaseActivateBackupSaved,
                oldSha,
                newSha,
                oldSha,
                oldGen,
                newGen,
                DateTimeOffset.UtcNow
            )
        );

        var selection = new ActualResultGetSelection(
            this.paths,
            new SimpleFakeReader(this.paths.RegistryDirectory),
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2)
        );

        var result = await selection.ActivateAsync();

        Assert.Equal(newGen, result.ActiveGeneration);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Fact]
    public void Corrupt_recovery_state_fails_closed()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.RecoveryStatePath)!);
        File.WriteAllText(this.paths.RecoveryStatePath, "{corrupt json");

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetRecovery.Load(this.paths.RecoveryStatePath)
        );

        Assert.Equal("CorruptRecoveryState", ex.FailureKind);
    }

    [Fact]
    public async Task Prepare_refuses_duplicate_when_Ready_target_exists_in_registry_without_B_and_without_marker()
    {
        this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));

        var provisioned = false;
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            ActualResultGetCommands.ExecutePrepareAsync(
                this.paths,
                this.paths.AdminEnvFilePath,
                new SimpleFakeReader(this.paths.RegistryDirectory),
                new ActualResultGetSeed(),
                (_, _, _, _, _, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not duplicate Ready target.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal("ExistingReadyTargetWithoutSettings", ex.FailureKind);
        Assert.NotNull(ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, newGen));
    }

    [Fact]
    public async Task Prepare_fails_and_preserves_recovery_state_when_published_B_points_to_different_Ready_generation()
    {
        this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        const string otherGen = "44444444444444444444444444444444";
        const string otherNonce = "dddddddddddddddddddddddddddddddddddddddddddddddd";

        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                otherGen,
                $"bbget_{otherGen}",
                104,
                $"bbgetr_{otherGen}",
                204,
                serverA,
                otherNonce,
                "Ready",
                newManifest.SchemaSha256,
                newManifest.FixtureSha256,
                DateTimeOffset.UtcNow.AddMinutes(-5)
            )
        );
        // Simulate a provisioner that created newGen, saved recovery marker,
        // but file B on disk was substituted with another valid Ready generation (otherGen)
        // Note: We only add otherGen inside the callback so pre-check passes.
        var freshRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-sub-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            Directory.CreateDirectory(freshRoot);
            Directory.CreateDirectory(Path.Combine(freshRoot, ".git"));
            Directory.CreateDirectory(Path.Combine(freshRoot, "server"));
            File.WriteAllText(Path.Combine(freshRoot, "server", "BrewBotApp.slnx"), "");
            var freshPaths = ActualResultGetPaths.ForRepositoryRoot(freshRoot);
            Directory.CreateDirectory(freshPaths.RegistryDirectory);
            var oldManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
            ReadDatabaseRegistry.SaveEntry(
                freshPaths.RegistryDirectory,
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
            File.WriteAllBytes(
                freshPaths.ActiveSettingsPathA,
                FormatSettingsBytes(
                    oldGen,
                    101,
                    201,
                    serverA,
                    oldNonce,
                    ActualResultGetSnapshot.PredecessorProfileId
                )
            );
            File.WriteAllText(
                freshPaths.AdminEnvFilePath,
                "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Username=admin_synthetic;Password=pass_synthetic;Database=postgres\"\n",
                new UTF8Encoding(false)
            );

            var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
                ActualResultGetCommands.ExecutePrepareAsync(
                    freshPaths,
                    freshPaths.AdminEnvFilePath,
                    new SimpleFakeReader(freshPaths.RegistryDirectory),
                    new ActualResultGetSeed(),
                    (_, manifest, targetB, regDir, srvId, _) =>
                    {
                        ReadDatabaseRegistry.SaveEntry(
                            regDir,
                            new ReadDatabaseRegistryEntry(
                                newGen,
                                $"bbget_{newGen}",
                                102,
                                $"bbgetr_{newGen}",
                                202,
                                srvId,
                                newNonce,
                                "Ready",
                                manifest.SchemaSha256,
                                manifest.FixtureSha256,
                                DateTimeOffset.UtcNow
                            )
                        );
                        ReadDatabaseRegistry.SaveEntry(
                            regDir,
                            new ReadDatabaseRegistryEntry(
                                otherGen,
                                $"bbget_{otherGen}",
                                104,
                                $"bbgetr_{otherGen}",
                                204,
                                srvId,
                                otherNonce,
                                "Ready",
                                manifest.SchemaSha256,
                                manifest.FixtureSha256,
                                DateTimeOffset.UtcNow.AddSeconds(1)
                            )
                        );
                        ActualResultGetRecovery.Save(
                            freshPaths.RecoveryStatePath,
                            new ActualResultGetRecoveryState(
                                ActualResultGetCommands.PrepareCommand,
                                ActualResultGetRecovery.PhasePrepareReadyUnpublished,
                                null,
                                null,
                                null,
                                oldGen,
                                newGen,
                                DateTimeOffset.UtcNow
                            )
                        );
                        Directory.CreateDirectory(Path.GetDirectoryName(targetB)!);
                        File.WriteAllBytes(
                            targetB,
                            FormatSettingsBytes(
                                otherGen,
                                104,
                                204,
                                srvId,
                                otherNonce,
                                ActualResultGetSnapshot.TargetProfileId
                            )
                        );
                        return Task.FromResult(
                            new ReadDatabaseIdentity(
                                newGen,
                                $"bbget_{newGen}",
                                102,
                                $"bbgetr_{newGen}",
                                202,
                                srvId,
                                newNonce,
                                manifest.SchemaSha256,
                                manifest.FixtureSha256
                            )
                        );
                    },
                    getEnvVar: (_, _) => null,
                    validateGitIgnoredAndUntracked: (_, _) => { },
                    loadEffectiveReader: path =>
                        ReadTestDatabaseSettings.FromSources(null, null, path),
                    getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
                )
            );

            Assert.Equal("ProvisionedIdentityMismatch", ex.FailureKind);
            Assert.True(File.Exists(freshPaths.RecoveryStatePath));
        }
        finally
        {
            if (Directory.Exists(freshRoot))
            {
                Directory.Delete(freshRoot, true);
            }
        }
    }

    [Fact]
    public async Task Prepare_fails_closed_if_A_changes_during_preparation()
    {
        this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        var mutatedA = FormatSettingsBytes(
            "55555555555555555555555555555555",
            105,
            205,
            serverA,
            "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",
            ActualResultGetSnapshot.PredecessorProfileId
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            ActualResultGetCommands.ExecutePrepareAsync(
                this.paths,
                this.paths.AdminEnvFilePath,
                new SimpleFakeReader(this.paths.RegistryDirectory),
                new ActualResultGetSeed(),
                (_, manifest, targetB, regDir, srvId, _) =>
                {
                    File.WriteAllBytes(this.paths.ActiveSettingsPathA, mutatedA);
                    ReadDatabaseRegistry.SaveEntry(
                        regDir,
                        new ReadDatabaseRegistryEntry(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            srvId,
                            newNonce,
                            "Ready",
                            manifest.SchemaSha256,
                            manifest.FixtureSha256,
                            DateTimeOffset.UtcNow
                        )
                    );
                    Directory.CreateDirectory(Path.GetDirectoryName(targetB)!);
                    File.WriteAllBytes(
                        targetB,
                        FormatSettingsBytes(
                            newGen,
                            102,
                            202,
                            srvId,
                            newNonce,
                            ActualResultGetSnapshot.TargetProfileId
                        )
                    );
                    return Task.FromResult(
                        new ReadDatabaseIdentity(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            srvId,
                            newNonce,
                            manifest.SchemaSha256,
                            manifest.FixtureSha256
                        )
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
            )
        );

        Assert.Equal("ActiveSettingsChangedDuringPrepare", ex.FailureKind);
    }

    [Fact]
    public void Rollback_recovery_rejects_substituted_A_and_B_with_identical_third_generation()
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var originalB = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var thirdBytes = FormatSettingsBytes(
            "66666666666666666666666666666666",
            106,
            206,
            serverA,
            "ffffffffffffffffffffffffffffffffffffffffffffffff",
            ActualResultGetSnapshot.TargetProfileId
        );

        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(this.paths.TargetSettingsPathB, thirdBytes);
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, thirdBytes);

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var originalBSha = ActualResultGetGuard.ComputeBytesSha256(originalB);
        var state = new ActualResultGetRecoveryState(
            ActualResultGetCommands.SelectCommand,
            ActualResultGetRecovery.PhaseRollbackReplacingA,
            originalBSha,
            originalBSha,
            oldSha,
            oldGen,
            newGen,
            DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetRecovery.ValidateCanProceedForRollback(state, this.paths)
        );

        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
    }

    [Theory]
    [InlineData(ActualResultGetRecovery.PhaseRollbackReplacingA, "zeros", "B", "rollback")]
    [InlineData(ActualResultGetRecovery.PhaseActivateBackupSaved, "zeros", "R", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseActivateBackupSaved, "R", "B", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseActivateVerifyingA, "R", "R", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseRollbackVerifyingA, "B", "B", "rollback")]
    [InlineData(ActualResultGetRecovery.PhaseActivateReplacingA, "B", "R", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseRollbackReplacingA, "R", "B", "rollback")]
    public async Task Recovery_rejects_corrupt_source_hash_and_phase_inconsistencies_while_preserving_marker_and_files(
        string phase,
        string sourceHashMode,
        string activeContentMode,
        string direction
    )
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);

        var activeBytes = activeContentMode == "B" ? newBytes : oldBytes;
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, activeBytes);

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
        var sourceSha = sourceHashMode switch
        {
            "zeros" => new string('0', 64),
            "R" => oldSha,
            "B" => newSha,
            _ => throw new ArgumentOutOfRangeException(nameof(sourceHashMode)),
        };

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                phase,
                sourceSha,
                newSha,
                oldSha,
                oldGen,
                newGen,
                DateTimeOffset.UtcNow
            )
        );
        var markerBefore = File.ReadAllBytes(this.paths.RecoveryStatePath);

        var selection = new ActualResultGetSelection(
            this.paths,
            new SimpleFakeReader(this.paths.RegistryDirectory),
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2)
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("UnresolvedRecoveryState", ex.FailureKind);
        Assert.Equal(markerBefore, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.Equal(activeBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
    }

    [Theory]
    [InlineData(ActualResultGetRecovery.PhaseActivateReplacingA, "R", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseActivateReplacingA, "B", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseActivateVerifyingA, "B", "activate")]
    [InlineData(ActualResultGetRecovery.PhaseRollbackReplacingA, "B", "rollback")]
    [InlineData(ActualResultGetRecovery.PhaseRollbackReplacingA, "R", "rollback")]
    [InlineData(ActualResultGetRecovery.PhaseRollbackVerifyingA, "R", "rollback")]
    public async Task Recovery_allows_safe_retry_for_consistent_interrupted_selection_phases(
        string phase,
        string activeContentMode,
        string direction
    )
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);
        File.WriteAllBytes(
            this.paths.ActiveSettingsPathA,
            activeContentMode == "B" ? newBytes : oldBytes
        );

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
        var sourceSha = direction == "activate" ? oldSha : newSha;

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                phase,
                sourceSha,
                newSha,
                oldSha,
                oldGen,
                newGen,
                DateTimeOffset.UtcNow
            )
        );

        var selection = new ActualResultGetSelection(
            this.paths,
            new SimpleFakeReader(this.paths.RegistryDirectory),
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2)
        );

        var result =
            direction == "activate"
                ? await selection.ActivateAsync()
                : await selection.RollbackAsync();

        Assert.Equal(direction == "activate" ? newGen : oldGen, result.ActiveGeneration);
        Assert.Equal(
            direction == "activate" ? newBytes : oldBytes,
            File.ReadAllBytes(this.paths.ActiveSettingsPathA)
        );
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Fact]
    public async Task Prepare_detects_B_modified_during_reuse_validation_and_fails_closed()
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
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
        var initialB = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var tamperedB = FormatSettingsBytes(
            "77777777777777777777777777777777",
            107,
            207,
            serverA,
            "121212121212121212121212121212121212121212121212",
            ActualResultGetSnapshot.TargetProfileId
        );
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(this.paths.TargetSettingsPathB, initialB);

        var reader = new SimpleFakeReader(
            this.paths.RegistryDirectory,
            onValidate: gen =>
            {
                if (gen == newGen)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedB);
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            ActualResultGetCommands.ExecutePrepareAsync(
                this.paths,
                this.paths.AdminEnvFilePath,
                reader,
                new ActualResultGetSeed(),
                (_, _, _, _, _, _) =>
                    throw new InvalidOperationException("Should not provision duplicate."),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
            )
        );

        Assert.Equal("TargetSettingsChangedDuringPrepare", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Prepare_detects_B_modified_during_new_publication_verification_and_preserves_marker()
    {
        var oldBytes = this.SeedOldActiveAndEnv();
        var tamperedB = FormatSettingsBytes(
            "88888888888888888888888888888888",
            108,
            208,
            serverA,
            "343434343434343434343434343434343434343434343434",
            ActualResultGetSnapshot.TargetProfileId
        );
        var reader = new SimpleFakeReader(
            this.paths.RegistryDirectory,
            onValidate: gen =>
            {
                if (gen == newGen)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedB);
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            ActualResultGetCommands.ExecutePrepareAsync(
                this.paths,
                this.paths.AdminEnvFilePath,
                reader,
                new ActualResultGetSeed(),
                (_, manifest, targetB, regDir, srvId, _) =>
                {
                    ReadDatabaseRegistry.SaveEntry(
                        regDir,
                        new ReadDatabaseRegistryEntry(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            srvId,
                            newNonce,
                            "Ready",
                            manifest.SchemaSha256,
                            manifest.FixtureSha256,
                            DateTimeOffset.UtcNow
                        )
                    );
                    ActualResultGetRecovery.Save(
                        this.paths.RecoveryStatePath,
                        new ActualResultGetRecoveryState(
                            ActualResultGetCommands.PrepareCommand,
                            ActualResultGetRecovery.PhasePrepareReadyUnpublished,
                            null,
                            null,
                            null,
                            oldGen,
                            newGen,
                            DateTimeOffset.UtcNow
                        )
                    );
                    Directory.CreateDirectory(Path.GetDirectoryName(targetB)!);
                    File.WriteAllBytes(
                        targetB,
                        FormatSettingsBytes(
                            newGen,
                            102,
                            202,
                            srvId,
                            newNonce,
                            ActualResultGetSnapshot.TargetProfileId
                        )
                    );
                    return Task.FromResult(
                        new ReadDatabaseIdentity(
                            newGen,
                            $"bbget_{newGen}",
                            102,
                            $"bbgetr_{newGen}",
                            202,
                            srvId,
                            newNonce,
                            manifest.SchemaSha256,
                            manifest.FixtureSha256
                        )
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => ActualResultGetSnapshot.TargetMigrations
            )
        );

        Assert.Equal("TargetSettingsChangedDuringPrepare", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
    }

    private byte[] SeedOldActiveAndEnv()
    {
        var oldManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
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
        File.WriteAllText(
            this.paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Username=admin_synthetic;Password=pass_synthetic;Database=postgres\"\n",
            new UTF8Encoding(false)
        );
        return oldBytes;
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

    private sealed class SimpleFakeReader(
        string registryDirectory,
        Action<string>? onValidate = null
    ) : IActualResultGetReader
    {
        private readonly string registryDirectory = registryDirectory;
        private readonly Action<string>? onValidate = onValidate;

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            this.onValidate?.Invoke(settings.Generation);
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
