using System.Net.Sockets;
using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetSelectionTests : IDisposable
{
    private const string serverA = "7400000000000000001";
    private const string oldGen = "11111111111111111111111111111111";
    private const string newGen = "22222222222222222222222222222222";
    private const string thirdGen = "33333333333333333333333333333333";
    private const string oldNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string newNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string thirdNonce = "cccccccccccccccccccccccccccccccccccccccccccccccc";

    private readonly string tempRoot;
    private readonly ActualResultGetPaths paths;

    public ActualResultGetSelectionTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-selection-" + Guid.NewGuid().ToString("N")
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
    public async Task Activate_backs_up_exact_A_to_R_validates_R_and_publishes_exact_B_to_A()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        var result = await selection.ActivateAsync();

        Assert.Equal("activate", result.Action);
        Assert.Equal(newGen, result.ActiveGeneration);
        Assert.Equal(oldGen, result.BackupGeneration);
        Assert.False(result.AlreadyInDesiredState);
        Assert.True(result.TargetBAvailabilityVerified);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.True(reader.ValidatedGenerations.Count >= 4);
    }

    [Fact]
    public async Task Repeated_activate_is_idempotent_and_does_not_modify_R()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        _ = await selection.ActivateAsync();
        var backupWriteTime = File.GetLastWriteTimeUtc(this.paths.BackupSettingsPathR);

        var second = await selection.ActivateAsync();

        Assert.True(second.AlreadyInDesiredState);
        Assert.Equal(newGen, second.ActiveGeneration);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(backupWriteTime, File.GetLastWriteTimeUtc(this.paths.BackupSettingsPathR));
    }

    [Fact]
    public async Task Activate_refuses_to_overwrite_foreign_existing_R()
    {
        var (oldBytes, _) = this.SeedReadyOldAndNew();
        var foreignBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, foreignBytes);

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("BackupConflict", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(foreignBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
    }

    [Fact]
    public async Task Activate_fails_closed_if_A_changes_between_verification_and_replacement()
    {
        this.SeedReadyOldAndNew();
        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            beforeReplaceHook: phase =>
            {
                if (phase == ActualResultGetRecovery.PhaseActivateReplacingA)
                {
                    File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("SourceChangedBeforeReplace", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Activate_restores_A_from_R_when_final_verification_fails_only_if_A_still_matches_B()
    {
        var (oldBytes, _) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory)
        {
            FailOnGenerationCallNumber = (newGen, 2),
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("PostReplaceVerificationFailed", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
    }

    [Fact]
    public async Task Rollback_restores_A_from_R_while_preserving_B_and_is_idempotent_on_repeat()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        _ = await selection.ActivateAsync();
        var rollback = await selection.RollbackAsync();

        Assert.Equal("rollback", rollback.Action);
        Assert.Equal(oldGen, rollback.ActiveGeneration);
        Assert.False(rollback.AlreadyInDesiredState);
        Assert.True(rollback.TargetBAvailabilityVerified);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));

        var repeated = await selection.RollbackAsync();
        Assert.True(repeated.AlreadyInDesiredState);
        Assert.Equal(oldGen, repeated.ActiveGeneration);
    }

    [Fact]
    public async Task Rollback_succeeds_when_B_is_unavailable_if_A_matches_B_both_are_Ready_and_R_is_live_valid()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        _ = await selection.ActivateAsync();
        reader.UnavailableGeneration = newGen;

        var rollback = await selection.RollbackAsync();

        Assert.Equal(oldGen, rollback.ActiveGeneration);
        Assert.False(rollback.TargetBAvailabilityVerified);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
    }

    [Fact]
    public async Task Rollback_always_blocks_when_R_is_invalid_and_never_touches_arbitrary_third_generation()
    {
        this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        _ = await selection.ActivateAsync();
        reader.UnavailableGeneration = oldGen;

        var invalidREx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("BackupValidationFailed", invalidREx.FailureKind);

        reader.UnavailableGeneration = null;
        var thirdBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, thirdBytes);

        var thirdEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("ActiveDoesNotMatchTarget", thirdEx.FailureKind);
        Assert.Equal(thirdBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Concurrent_ReadLifecycleLock_contention_fails_closed()
    {
        this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader, lockTimeout: TimeSpan.FromMilliseconds(150));

        await using var held = await ReadLifecycleLock.AcquireAsync(
            this.paths.RegistryDirectory,
            TimeSpan.FromSeconds(1)
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("LockContention", ex.FailureKind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Activate_and_rollback_preserve_exact_bytes_with_and_without_utf8_bom(
        bool includeBom
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew(includeBom);
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        var activate = await selection.ActivateAsync();
        Assert.Equal(newGen, activate.ActiveGeneration);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));

        var rollback = await selection.RollbackAsync();
        Assert.Equal(oldGen, rollback.ActiveGeneration);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
    }

    [Fact]
    public async Task PublishExactBytesAsync_rejects_corrupt_utf8_and_invalid_keys_and_leaves_no_temp_files()
    {
        var target = this.paths.BackupSettingsPathR;
        var dir = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(dir);

        var corruptUtf8 = new byte[] { 0xFF, 0xFE, 0xC0, 0xAF };
        await Assert.ThrowsAnyAsync<Exception>(() =>
            ReadSettingsPublisher.PublishExactBytesAsync(
                target,
                corruptUtf8,
                expectedCurrentSha256: null,
                requireAbsent: true,
                repositoryRoot: this.tempRoot,
                validateTargetPath: (_, _) => { }
            )
        );
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));

        var adminKeyBytes = Encoding.UTF8.GetBytes(
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Username=admin;Password=p\"\n"
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ReadSettingsPublisher.PublishExactBytesAsync(
                target,
                adminKeyBytes,
                expectedCurrentSha256: null,
                requireAbsent: true,
                repositoryRoot: this.tempRoot,
                validateTargetPath: (_, _) => { }
            )
        );
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Fact]
    public async Task Activate_rejects_target_B_modified_after_validation_before_replace()
    {
        var (oldBytes, _) = this.SeedReadyOldAndNew();
        var tamperedB = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            beforeReplaceHook: phase =>
            {
                if (phase == ActualResultGetRecovery.PhaseActivateReplacingA)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedB);
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("TargetChangedBeforeReplace", ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Rollback_rejects_backup_R_modified_after_validation_before_replace()
    {
        var (_, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var initialSelection = this.CreateSelection(reader);
        _ = await initialSelection.ActivateAsync();

        var tamperedR = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var rollbackSelection = this.CreateSelection(
            reader,
            beforeReplaceHook: phase =>
            {
                if (phase == ActualResultGetRecovery.PhaseRollbackReplacingA)
                {
                    File.WriteAllBytes(this.paths.BackupSettingsPathR, tamperedR);
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            rollbackSelection.RollbackAsync()
        );

        Assert.Equal("BackupChangedBeforeReplace", ex.FailureKind);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Activate_and_rollback_reject_unfinished_registry_stages()
    {
        this.SeedReadyOldAndNew();
        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                thirdGen,
                $"bbget_{thirdGen}",
                0,
                $"bbgetr_{thirdGen}",
                203,
                serverA,
                thirdNonce,
                "RoleCommitted",
                ActualResultGetSnapshot.TargetSchemaSha256,
                ActualResultGetSnapshot.TargetFixtureSha256,
                DateTimeOffset.UtcNow
            )
        );

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        var actEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnfinishedRegistryStage", actEx.FailureKind);

        var rbEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnfinishedRegistryStage", rbEx.FailureKind);
    }

    [Fact]
    public async Task Cancellation_during_final_verification_restores_own_bytes_with_independent_token_for_both_directions()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        using var activateCts = new CancellationTokenSource();
        var reader = new FakeReader(this.paths.RegistryDirectory)
        {
            CancelOnGenerationCallNumber = (newGen, 2, activateCts),
        };
        var selection = this.CreateSelection(reader);

        var actEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync(activateCts.Token)
        );
        Assert.Equal("PostReplaceVerificationFailed", actEx.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));

        // Now complete activate normally, then test cancellation during rollback final verification
        reader.CancelOnGenerationCallNumber = null;
        _ = await selection.ActivateAsync();

        using var rollbackCts = new CancellationTokenSource();
        reader.CancelOnGenerationCallNumber = (oldGen, reader.CountFor(oldGen) + 2, rollbackCts);

        var rbEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync(rollbackCts.Token)
        );
        Assert.Equal("PostReplaceVerificationFailed", rbEx.FailureKind);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Fact]
    public async Task Rollback_rejects_identity_mismatch_on_B_instead_of_treating_it_as_unavailable()
    {
        var (_, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        _ = await selection.ActivateAsync();

        reader.MismatchGeneration = newGen;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("LiveIdentityMismatch", ex.FailureKind);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Activate_detects_external_replacement_of_A_during_final_verification_and_preserves_external_bytes_and_marker()
    {
        var (oldBytes, _) = this.SeedReadyOldAndNew();
        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var reader = new FakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (gen, callNumber) =>
            {
                if (gen == newGen && callNumber == 2)
                {
                    File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal("ActiveModifiedExternally", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(ActualResultGetRecovery.PhaseActivateRestoreFailed, state!.Phase);
    }

    [Fact]
    public async Task Rollback_detects_external_replacement_of_A_during_final_verification_and_preserves_external_bytes_and_marker()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        _ = await selection.ActivateAsync();

        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var expectedCallNumber = reader.CountFor(oldGen) + 2;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == oldGen && callNumber == expectedCallNumber)
            {
                File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
            }
        };

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("ActiveModifiedExternally", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(ActualResultGetRecovery.PhaseRollbackRestoreFailed, state!.Phase);
    }

    [Theory]
    [InlineData("modify-b-during-validate-b", "SettingsFileChangedDuringValidation")]
    [InlineData("delete-r-during-verify-a", "BackupChangedDuringVerification")]
    [InlineData("modify-r-during-verify-a", "BackupChangedDuringVerification")]
    [InlineData("modify-b-during-verify-a", "TargetChangedDuringVerification")]
    [InlineData("delete-b-during-verify-a", "TargetChangedDuringVerification")]
    public async Task Activate_fails_closed_when_B_or_R_changes_during_validation_or_final_verification(
        string scenario,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var tamperedBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var reader = new FakeReader(this.paths.RegistryDirectory)
        {
            OnValidateCall = (gen, callNumber) =>
            {
                if (scenario == "modify-b-during-validate-b" && gen == newGen && callNumber == 1)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedBytes);
                }
                else if (scenario == "delete-r-during-verify-a" && gen == newGen && callNumber == 2)
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else if (scenario == "modify-r-during-verify-a" && gen == newGen && callNumber == 2)
                {
                    File.WriteAllBytes(this.paths.BackupSettingsPathR, tamperedBytes);
                }
                else if (scenario == "modify-b-during-verify-a" && gen == newGen && callNumber == 2)
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedBytes);
                }
                else if (scenario == "delete-b-during-verify-a" && gen == newGen && callNumber == 2)
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }
            },
        };
        var selection = this.CreateSelection(reader);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );

        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));

        if (scenario == "modify-b-during-validate-b")
        {
            Assert.Equal(tamperedBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
            Assert.False(File.Exists(this.paths.BackupSettingsPathR));
            return;
        }

        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        if (scenario == "delete-r-during-verify-a")
        {
            Assert.False(File.Exists(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else if (scenario == "modify-r-during-verify-a")
        {
            Assert.Equal(tamperedBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else if (scenario == "modify-b-during-verify-a")
        {
            Assert.Equal(tamperedBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }
        else if (scenario == "delete-b-during-verify-a")
        {
            Assert.False(File.Exists(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }

        reader.OnValidateCall = null;
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
    }

    [Theory]
    [InlineData("delete-r-during-verify-a", "BackupChangedDuringVerification")]
    [InlineData("modify-r-during-verify-a", "BackupChangedDuringVerification")]
    [InlineData("delete-b-during-verify-a", "TargetChangedDuringVerification")]
    [InlineData("modify-b-during-verify-a", "TargetChangedDuringVerification")]
    public async Task Rollback_fails_closed_when_R_or_B_changes_during_final_verification(
        string scenario,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        _ = await selection.ActivateAsync();

        var tamperedBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.TargetProfileId
        );
        var expectedCallNumber = reader.CountFor(oldGen) + 2;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == oldGen && callNumber == expectedCallNumber)
            {
                if (scenario == "delete-r-during-verify-a")
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else if (scenario == "modify-r-during-verify-a")
                {
                    File.WriteAllBytes(this.paths.BackupSettingsPathR, tamperedBytes);
                }
                else if (scenario == "delete-b-during-verify-a")
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }
                else
                {
                    File.WriteAllBytes(this.paths.TargetSettingsPathB, tamperedBytes);
                }
            }
        };

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));

        if (scenario == "delete-r-during-verify-a")
        {
            Assert.False(File.Exists(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else if (scenario == "modify-r-during-verify-a")
        {
            Assert.Equal(tamperedBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else if (scenario == "delete-b-during-verify-a")
        {
            Assert.False(File.Exists(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }
        else
        {
            Assert.Equal(tamperedBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }

        reader.OnValidateCall = null;
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Simultaneous_auxiliary_file_loss_and_external_A_modification_preserves_external_A_and_blocks_retry(
        string direction
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        if (direction == "rollback")
        {
            _ = await selection.ActivateAsync();
        }

        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                if (direction == "activate")
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }

                File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
            }
        };

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("ActiveModifiedExternally", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateRestoreFailed
                : ActualResultGetRecovery.PhaseRollbackRestoreFailed,
            state!.Phase
        );

        if (direction == "activate")
        {
            Assert.False(File.Exists(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else
        {
            Assert.False(File.Exists(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }

        reader.OnValidateCall = null;
        var retryEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryEx.FailureKind);
    }

    [Theory]
    [InlineData("activate", "BackupChangedDuringVerification")]
    [InlineData("rollback", "TargetChangedDuringVerification")]
    public async Task Simultaneous_reader_failure_and_auxiliary_file_loss_restores_owned_A_and_preserves_conflict_and_marker(
        string direction,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        if (direction == "rollback")
        {
            _ = await selection.ActivateAsync();
        }

        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        reader.FailOnGenerationCallNumber = (targetGen, targetCallNumber);
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                if (direction == "activate")
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }
            }
        };

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(
            direction == "activate" ? oldBytes : newBytes,
            File.ReadAllBytes(this.paths.ActiveSettingsPathA)
        );
        Assert.True(File.Exists(this.paths.RecoveryStatePath));

        if (direction == "activate")
        {
            Assert.False(File.Exists(this.paths.BackupSettingsPathR));
            Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        }
        else
        {
            Assert.False(File.Exists(this.paths.TargetSettingsPathB));
            Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        }

        reader.OnValidateCall = null;
        reader.FailOnGenerationCallNumber = null;
        var retryEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryEx.FailureKind);
    }

    [Theory]
    [InlineData("pg-42501", "42501")]
    [InlineData("pg-28P01", "28P01")]
    [InlineData("nested-pg-42501-in-npgsql", "42501")]
    [InlineData("nested-pg-42P01-in-io", "42P01")]
    [InlineData("cancel-top", null)]
    [InlineData("cancel-in-npgsql", null)]
    [InlineData("bare-npgsql", null)]
    [InlineData("bare-io", null)]
    public async Task Rollback_blocks_on_server_errors_auth_errors_cancellation_and_non_transport_exceptions_on_B(
        string errorKind,
        string? expectedSqlState
    )
    {
        var (_, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        _ = await selection.ActivateAsync();

        reader.CustomFailureForGeneration = (
            newGen,
            errorKind switch
            {
                "pg-42501" => new PostgresException(
                    "permission denied for table",
                    "ERROR",
                    "ERROR",
                    "42501"
                ),
                "pg-28P01" => new PostgresException(
                    "password authentication failed",
                    "FATAL",
                    "FATAL",
                    "28P01"
                ),
                "nested-pg-42501-in-npgsql" => new NpgsqlException(
                    "wrapped server denial",
                    new PostgresException("permission denied", "ERROR", "ERROR", "42501")
                ),
                "nested-pg-42P01-in-io" => new IOException(
                    "wrapped schema error",
                    new PostgresException("undefined table", "ERROR", "ERROR", "42P01")
                ),
                "cancel-top" => new OperationCanceledException("cancelled"),
                "cancel-in-npgsql" => new NpgsqlException(
                    "cancelled during query",
                    new TaskCanceledException("cancelled")
                ),
                "bare-npgsql" => new NpgsqlException(
                    "generic npgsql error without transport cause"
                ),
                "bare-io" => new IOException("generic io error without transport cause"),
                _ => throw new ArgumentOutOfRangeException(nameof(errorKind)),
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );

        Assert.Equal("LiveValidationFailed", ex.FailureKind);
        Assert.Equal(expectedSqlState, ex.SqlState);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Theory]
    [InlineData("activate", "r", "BackupChangedDuringVerification")]
    [InlineData("activate", "b", "TargetChangedDuringVerification")]
    [InlineData("rollback", "r", "BackupChangedDuringVerification")]
    [InlineData("rollback", "b", "TargetChangedDuringVerification")]
    public async Task Final_verification_restores_owned_A_when_auxiliary_file_is_locked_for_both_directions(
        string direction,
        string lockedTarget,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        if (direction == "rollback")
        {
            _ = await selection.ActivateAsync();
        }

        var expectedInputA = direction == "activate" ? oldBytes : newBytes;
        Assert.Equal(expectedInputA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));

        var lockedPath =
            lockedTarget == "r" ? this.paths.BackupSettingsPathR : this.paths.TargetSettingsPathB;
        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        FileStream? lockHandle = null;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                lockHandle = new FileStream(
                    lockedPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.None
                );
            }
        };

        ActualResultGetOperationException ex;
        try
        {
            ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
                direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
            );
            Assert.NotNull(lockHandle);
        }
        finally
        {
            lockHandle?.Dispose();
        }

        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(expectedInputA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));

        reader.OnValidateCall = null;
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
    }

    [Theory]
    [InlineData("activate", "r", "BackupChangedDuringVerification")]
    [InlineData("activate", "b", "TargetChangedDuringVerification")]
    [InlineData("rollback", "r", "BackupChangedDuringVerification")]
    [InlineData("rollback", "b", "TargetChangedDuringVerification")]
    public async Task Simultaneous_reader_failure_and_locked_auxiliary_file_restores_owned_A_and_preserves_conflict_and_marker(
        string direction,
        string lockedTarget,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        if (direction == "rollback")
        {
            _ = await selection.ActivateAsync();
        }

        var expectedInputA = direction == "activate" ? oldBytes : newBytes;
        Assert.Equal(expectedInputA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));

        var lockedPath =
            lockedTarget == "r" ? this.paths.BackupSettingsPathR : this.paths.TargetSettingsPathB;
        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        reader.FailOnGenerationCallNumber = (targetGen, targetCallNumber);
        FileStream? lockHandle = null;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                lockHandle = new FileStream(
                    lockedPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.None
                );
            }
        };

        ActualResultGetOperationException ex;
        try
        {
            ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
                direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
            );
            Assert.NotNull(lockHandle);
        }
        finally
        {
            lockHandle?.Dispose();
        }

        Assert.Equal(expectedFailureKind, ex.FailureKind);
        Assert.Equal(expectedInputA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));

        reader.OnValidateCall = null;
        reader.FailOnGenerationCallNumber = null;
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
    }

    [Theory]
    [InlineData("activate", "r")]
    [InlineData("activate", "b")]
    [InlineData("rollback", "r")]
    [InlineData("rollback", "b")]
    public async Task Simultaneous_locked_auxiliary_file_and_external_A_modification_preserves_external_A_and_blocks_retry(
        string direction,
        string lockedTarget
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);
        if (direction == "rollback")
        {
            _ = await selection.ActivateAsync();
        }

        var expectedInputA = direction == "activate" ? oldBytes : newBytes;
        Assert.Equal(expectedInputA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));

        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var lockedPath =
            lockedTarget == "r" ? this.paths.BackupSettingsPathR : this.paths.TargetSettingsPathB;
        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        FileStream? lockHandle = null;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                lockHandle = new FileStream(
                    lockedPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.None
                );
                File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
            }
        };

        ActualResultGetOperationException ex;
        try
        {
            ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
                direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
            );
            Assert.NotNull(lockHandle);
        }
        finally
        {
            lockHandle?.Dispose();
        }

        Assert.Equal("ActiveModifiedExternally", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateRestoreFailed
                : ActualResultGetRecovery.PhaseRollbackRestoreFailed,
            state!.Phase
        );

        reader.OnValidateCall = null;
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
    }

    private ActualResultGetSelection CreateSelection(
        IActualResultGetReader reader,
        TimeSpan? lockTimeout = null,
        Action<string>? beforeReplaceHook = null
    ) =>
        new(
            this.paths,
            reader,
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: lockTimeout ?? TimeSpan.FromSeconds(2),
            beforeReplaceHook: beforeReplaceHook
        );

    private static readonly Lazy<ReadDatabaseManifest> cachedOldManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedNewManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest
    );

    private (byte[] OldBytes, byte[] NewBytes) SeedReadyOldAndNew(bool includeBom = false)
    {
        var oldManifest = cachedOldManifest.Value;
        var newManifest = cachedNewManifest.Value;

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

        var oldBytes = FormatSettingsBytes(
            oldGen,
            101,
            201,
            serverA,
            oldNonce,
            ActualResultGetSnapshot.PredecessorProfileId,
            includeBom
        );
        var newBytes = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId,
            includeBom
        );

        File.WriteAllBytes(this.paths.ActiveSettingsPathA, oldBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(this.paths.TargetSettingsPathB, newBytes);

        return (oldBytes, newBytes);
    }

    private static byte[] FormatSettingsBytes(
        string generation,
        uint dbOid,
        uint roleOid,
        string serverIdentity,
        string nonce,
        string profileId,
        bool includeBom = false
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
        var body = new UTF8Encoding(false).GetBytes(content);
        return includeBom ? [0xEF, 0xBB, 0xBF, .. body] : body;
    }

    private sealed class FakeReader(string registryDirectory) : IActualResultGetReader
    {
        private readonly string registryDirectory = registryDirectory;
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

        public List<string> ValidatedGenerations { get; } = [];

        public string? UnavailableGeneration { get; set; }

        public string? MismatchGeneration { get; set; }

        public (string Generation, int CallNumber)? FailOnGenerationCallNumber { get; set; }

        public (
            string Generation,
            int CallNumber,
            CancellationTokenSource Cts
        )? CancelOnGenerationCallNumber { get; set; }

        public Action<string, int>? OnValidateCall { get; set; }

        public (string Generation, Exception Exception)? CustomFailureForGeneration { get; set; }

        public int CountFor(string generation) =>
            this.counts.TryGetValue(generation, out var current) ? current : 0;

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            this.ValidatedGenerations.Add(settings.Generation);
            this.counts[settings.Generation] = this.counts.TryGetValue(
                settings.Generation,
                out var current
            )
                ? current + 1
                : 1;

            this.OnValidateCall?.Invoke(settings.Generation, this.counts[settings.Generation]);

            if (
                this.CancelOnGenerationCallNumber is { } cancel
                && cancel.Generation == settings.Generation
                && this.counts[settings.Generation] == cancel.CallNumber
            )
            {
                cancel.Cts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (
                this.CustomFailureForGeneration is { } custom
                && string.Equals(custom.Generation, settings.Generation, StringComparison.Ordinal)
            )
            {
                throw custom.Exception;
            }

            if (
                string.Equals(
                    this.UnavailableGeneration,
                    settings.Generation,
                    StringComparison.Ordinal
                )
            )
            {
                throw new NpgsqlException(
                    "Simulated reader connection unavailable.",
                    new SocketException((int)SocketError.ConnectionRefused)
                );
            }

            if (
                this.FailOnGenerationCallNumber is { } fail
                && fail.Generation == settings.Generation
                && this.counts[settings.Generation] == fail.CallNumber
            )
            {
                throw new InvalidOperationException("Simulated live validation failure.");
            }

            var entry =
                ReadDatabaseRegistry.FindEntry(this.registryDirectory, settings.Generation)
                ?? throw new InvalidOperationException("Missing registry entry.");

            var returnedDbOid = string.Equals(
                this.MismatchGeneration,
                settings.Generation,
                StringComparison.Ordinal
            )
                ? entry.DatabaseOid + 999
                : entry.DatabaseOid;

            return Task.FromResult(
                new ReadDatabaseIdentity(
                    entry.Generation,
                    entry.DatabaseName,
                    returnedDbOid,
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
