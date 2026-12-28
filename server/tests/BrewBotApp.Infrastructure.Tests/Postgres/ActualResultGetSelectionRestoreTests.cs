using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetSelectionRestoreTests : IDisposable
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

    public ActualResultGetSelectionRestoreTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-restore-" + Guid.NewGuid().ToString("N")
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

    [Theory]
    [InlineData("activate", "delete-r", "BackupChangedDuringVerification")]
    [InlineData("activate", "delete-b", "TargetChangedDuringVerification")]
    [InlineData("rollback", "delete-r", "BackupChangedDuringVerification")]
    [InlineData("rollback", "delete-b", "TargetChangedDuringVerification")]
    public async Task Compensation_write_failure_preserves_primary_auxiliary_conflict_retains_marker_and_blocks_retry(
        string direction,
        string auxAction,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);

        if (direction == "rollback")
        {
            var setup = this.CreateSelection(reader);
            _ = await setup.ActivateAsync();
        }

        var failCompensationWrite = false;
        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;

        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                if (auxAction == "delete-r")
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }
            }
        };

        var selection = this.CreateSelection(
            reader,
            beforeReplaceHook: phase =>
            {
                if (
                    phase
                    is ActualResultGetRecovery.PhaseActivateRestoreFailed
                        or ActualResultGetRecovery.PhaseRollbackRestoreFailed
                )
                {
                    failCompensationWrite = true;
                    throw new IOException("Simulated disk full before compensation replace.");
                }
            }
        );

        var stderr = new StringWriter();
        var exitCode = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => selection,
            stdout: new StringWriter(),
            stderr: stderr
        );

        Assert.True(failCompensationWrite);
        Assert.Equal(1, exitCode);

        var diag = stderr.ToString().Trim();
        Assert.Contains($"failure={expectedFailureKind}", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=WriteFailed", diag, StringComparison.Ordinal);
        Assert.DoesNotContain(this.tempRoot, diag, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated disk full", diag, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic_pass", diag, StringComparison.Ordinal);

        // Active file A was NOT restored because compensation write failed before replace.
        var expectedPublishedBytes = direction == "activate" ? newBytes : oldBytes;
        Assert.Equal(expectedPublishedBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));

        // Manual-only restore-failed marker is persisted and blocks both activate and rollback retries.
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
        var cleanSelection = this.CreateSelection(reader);
        var retryActivate = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            cleanSelection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryActivate.FailureKind);
        var retryRollback = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            cleanSelection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryRollback.FailureKind);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Compensation_write_failure_after_reader_error_preserves_primary_cause_and_prevents_silent_reselection_on_retry(
        string direction
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);

        if (direction == "rollback")
        {
            var setup = this.CreateSelection(reader);
            _ = await setup.ActivateAsync();
        }

        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        var readerFailed = false;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                readerFailed = true;
                throw new InvalidOperationException("Simulated verify-a reader failure.");
            }
        };

        var selection = this.CreateSelection(
            reader,
            beforeReplaceHook: phase =>
            {
                if (
                    readerFailed
                    && phase
                        is ActualResultGetRecovery.PhaseActivateRestoreFailed
                            or ActualResultGetRecovery.PhaseRollbackRestoreFailed
                )
                {
                    throw new IOException("Simulated interrupted compensation write.");
                }
            }
        );

        var stderr = new StringWriter();
        var exitCode = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => selection,
            stdout: new StringWriter(),
            stderr: stderr
        );

        Assert.Equal(1, exitCode);
        var diag = stderr.ToString().Trim();
        Assert.Contains("failure=PostReplaceVerificationFailed", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=WriteFailed", diag, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated", diag, StringComparison.Ordinal);

        // A still has published bytes, B and R intact, marker is manual-only so retry CANNOT silently reselect A.
        var expectedPublishedBytes = direction == "activate" ? newBytes : oldBytes;
        Assert.Equal(expectedPublishedBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));

        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateRestoreFailed
                : ActualResultGetRecovery.PhaseRollbackRestoreFailed,
            state!.Phase
        );

        reader.OnValidateCall = null;
        var cleanSelection = this.CreateSelection(reader);
        var retrySame = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate"
                ? cleanSelection.ActivateAsync()
                : cleanSelection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retrySame.FailureKind);

        var retryOpposite = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate"
                ? cleanSelection.RollbackAsync()
                : cleanSelection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", retryOpposite.FailureKind);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Cli_diagnostics_distinguish_confirmed_restore_from_external_A_skip_in_both_directions(
        string direction
    )
    {
        // 1. Confirmed restore on ordinary verify-a failure -> compensation=Restored, marker cleared.
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);
        if (direction == "rollback")
        {
            _ = await this.CreateSelection(reader).ActivateAsync();
        }

        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                throw new InvalidOperationException("Simulated verify-a failure.");
            }
        };

        var restoreStderr = new StringWriter();
        var restoreExit = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => this.CreateSelection(reader),
            stdout: new StringWriter(),
            stderr: restoreStderr
        );

        Assert.Equal(1, restoreExit);
        var restoreDiag = restoreStderr.ToString().Trim();
        Assert.Contains(
            "failure=PostReplaceVerificationFailed",
            restoreDiag,
            StringComparison.Ordinal
        );
        Assert.Contains("compensation=Restored", restoreDiag, StringComparison.Ordinal);
        Assert.Equal(
            direction == "activate" ? oldBytes : newBytes,
            File.ReadAllBytes(this.paths.ActiveSettingsPathA)
        );
        Assert.False(File.Exists(this.paths.RecoveryStatePath));

        // 2. External modification of A during verify-a -> ActiveModifiedExternally + compensation=SkippedExternalA.
        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var nextTargetCall = reader.CountFor(targetGen) + 2;
        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == nextTargetCall)
            {
                File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
            }
        };

        var skipStderr = new StringWriter();
        var skipExit = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => this.CreateSelection(reader),
            stdout: new StringWriter(),
            stderr: skipStderr
        );

        Assert.Equal(1, skipExit);
        var skipDiag = skipStderr.ToString().Trim();
        Assert.Contains("failure=ActiveModifiedExternally", skipDiag, StringComparison.Ordinal);
        Assert.Contains("compensation=SkippedExternalA", skipDiag, StringComparison.Ordinal);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
    }

    [Theory]
    [InlineData("activate", "R")]
    [InlineData("activate", "B")]
    [InlineData("rollback", "B")]
    [InlineData("rollback", "R")]
    public async Task Interrupted_manual_only_restore_phase_blocks_retry_before_and_after_compensation_replace(
        string direction,
        string activeContentMode
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.BackupSettingsPathR)!);
        File.WriteAllBytes(this.paths.BackupSettingsPathR, oldBytes);
        var activeBytes = activeContentMode == "B" ? newBytes : oldBytes;
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, activeBytes);

        var oldSha = ActualResultGetGuard.ComputeBytesSha256(oldBytes);
        var newSha = ActualResultGetGuard.ComputeBytesSha256(newBytes);
        var phase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateRestoreFailed
                : ActualResultGetRecovery.PhaseRollbackRestoreFailed;

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                phase,
                direction == "activate" ? oldSha : newSha,
                newSha,
                oldSha,
                oldGen,
                newGen,
                DateTimeOffset.UtcNow
            )
        );
        var markerBefore = File.ReadAllBytes(this.paths.RecoveryStatePath);

        var selection = this.CreateSelection(new RestoreFakeReader(this.paths.RegistryDirectory));
        var actEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.ActivateAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", actEx.FailureKind);

        var rbEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            selection.RollbackAsync()
        );
        Assert.Equal("UnresolvedRecoveryState", rbEx.FailureKind);

        Assert.Equal(markerBefore, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.Equal(activeBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
    }

    [Theory]
    [InlineData("activate", "delete-r", "BackupChangedDuringVerification")]
    [InlineData("rollback", "delete-b", "TargetChangedDuringVerification")]
    public async Task Intent_save_failure_before_compensation_does_not_modify_A_preserves_marker_and_reports_primary_cause_and_unconfirmed(
        string direction,
        string auxAction,
        string expectedFailureKind
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);

        if (direction == "rollback")
        {
            _ = await this.CreateSelection(reader).ActivateAsync();
        }

        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        byte[]? markerBeforeIntentSave = null;
        var intentSaveInjected = false;

        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                if (auxAction == "delete-r")
                {
                    File.Delete(this.paths.BackupSettingsPathR);
                }
                else
                {
                    File.Delete(this.paths.TargetSettingsPathB);
                }

                markerBeforeIntentSave = File.ReadAllBytes(this.paths.RecoveryStatePath);
            }
        };

        var selection = this.CreateSelection(
            reader,
            beforeRecoverySaveHook: phase =>
            {
                if (
                    phase
                    is ActualResultGetRecovery.PhaseActivateRestoreFailed
                        or ActualResultGetRecovery.PhaseRollbackRestoreFailed
                )
                {
                    intentSaveInjected = true;
                    throw new IOException("Simulated recovery marker save failure.");
                }
            }
        );

        var stderr = new StringWriter();
        var exitCode = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => selection,
            stdout: new StringWriter(),
            stderr: stderr
        );

        Assert.True(intentSaveInjected);
        Assert.Equal(1, exitCode);
        var diag = stderr.ToString().Trim();
        Assert.Contains($"failure={expectedFailureKind}", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=Unconfirmed", diag, StringComparison.Ordinal);
        Assert.DoesNotContain(this.tempRoot, diag, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated", diag, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic_pass", diag, StringComparison.Ordinal);

        // Compensation must NOT run when intent Save fails: A remains published bytes and prior marker is preserved.
        var expectedPublishedBytes = direction == "activate" ? newBytes : oldBytes;
        Assert.Equal(expectedPublishedBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.NotNull(markerBeforeIntentSave);
        Assert.Equal(markerBeforeIntentSave, File.ReadAllBytes(this.paths.RecoveryStatePath));
    }

    [Theory]
    [InlineData("activate", "BackupChangedDuringVerification")]
    [InlineData("rollback", "TargetChangedDuringVerification")]
    public async Task Simultaneous_external_A_and_auxiliary_conflict_reports_both_causes_and_handles_intent_save_failure(
        string direction,
        string expectedAuxConflict
    )
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);
        if (direction == "rollback")
        {
            _ = await this.CreateSelection(reader).ActivateAsync();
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
        byte[]? markerBeforeIntentSave = null;
        var intentSaveInjected = false;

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
                markerBeforeIntentSave = File.ReadAllBytes(this.paths.RecoveryStatePath);
            }
        };

        var selection = this.CreateSelection(
            reader,
            beforeRecoverySaveHook: phase =>
            {
                if (
                    phase
                    is ActualResultGetRecovery.PhaseActivateRestoreFailed
                        or ActualResultGetRecovery.PhaseRollbackRestoreFailed
                )
                {
                    intentSaveInjected = true;
                    throw new IOException("Simulated recovery marker save failure.");
                }
            }
        );

        var stderr = new StringWriter();
        var exitCode = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => selection,
            stdout: new StringWriter(),
            stderr: stderr
        );

        Assert.True(intentSaveInjected);
        Assert.Equal(1, exitCode);
        var diag = stderr.ToString().Trim();
        Assert.Contains("failure=ActiveModifiedExternally", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=Unconfirmed", diag, StringComparison.Ordinal);
        Assert.Contains($"auxiliary={expectedAuxConflict}", diag, StringComparison.Ordinal);
        Assert.DoesNotContain(this.tempRoot, diag, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated", diag, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic_pass", diag, StringComparison.Ordinal);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.NotNull(markerBeforeIntentSave);
        Assert.Equal(markerBeforeIntentSave, File.ReadAllBytes(this.paths.RecoveryStatePath));
        _ = oldBytes;
        _ = newBytes;
    }

    [Theory]
    [InlineData("activate", "BackupChangedDuringVerification")]
    [InlineData("rollback", "TargetChangedDuringVerification")]
    public async Task Simultaneous_external_A_and_auxiliary_conflict_without_save_error_reports_SkippedExternalA_and_auxiliary_token(
        string direction,
        string expectedAuxConflict
    )
    {
        var (_, _) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);
        if (direction == "rollback")
        {
            _ = await this.CreateSelection(reader).ActivateAsync();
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

        var stderr = new StringWriter();
        var exitCode = await ActualResultGetCommands.RunSelectAsync(
            [ActualResultGetCommands.SelectCommand, direction],
            createSelection: () => this.CreateSelection(reader),
            stdout: new StringWriter(),
            stderr: stderr
        );

        Assert.Equal(1, exitCode);
        var diag = stderr.ToString().Trim();
        Assert.Contains("failure=ActiveModifiedExternally", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=SkippedExternalA", diag, StringComparison.Ordinal);
        Assert.Contains($"auxiliary={expectedAuxConflict}", diag, StringComparison.Ordinal);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Unreadable_active_A_during_compensation_reports_Unconfirmed_and_never_labels_as_SkippedExternalA(
        string direction
    )
    {
        var (_, _) = this.SeedReadyOldAndNew();
        var reader = new RestoreFakeReader(this.paths.RegistryDirectory);
        if (direction == "rollback")
        {
            _ = await this.CreateSelection(reader).ActivateAsync();
        }

        var targetGen = direction == "activate" ? newGen : oldGen;
        var targetCallNumber = direction == "activate" ? 2 : reader.CountFor(oldGen) + 2;
        FileStream? activeLock = null;

        reader.OnValidateCall = (gen, callNumber) =>
        {
            if (gen == targetGen && callNumber == targetCallNumber)
            {
                activeLock = new FileStream(
                    this.paths.ActiveSettingsPathA,
                    FileMode.Open,
                    FileAccess.ReadWrite,
                    FileShare.None
                );
                throw new InvalidOperationException("Simulated verify-a failure with locked A.");
            }
        };

        var stderr = new StringWriter();
        int exitCode;
        try
        {
            exitCode = await ActualResultGetCommands.RunSelectAsync(
                [ActualResultGetCommands.SelectCommand, direction],
                createSelection: () => this.CreateSelection(reader),
                stdout: new StringWriter(),
                stderr: stderr
            );
        }
        finally
        {
            activeLock?.Dispose();
        }

        Assert.Equal(1, exitCode);
        var diag = stderr.ToString().Trim();
        Assert.Contains("failure=PostReplaceVerificationFailed", diag, StringComparison.Ordinal);
        Assert.Contains("compensation=Unconfirmed", diag, StringComparison.Ordinal);
        Assert.DoesNotContain("SkippedExternalA", diag, StringComparison.Ordinal);
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
    }

    private ActualResultGetSelection CreateSelection(
        IActualResultGetReader reader,
        Action<string, string>? validateGitIgnoredAndUntracked = null,
        Action<string>? beforeReplaceHook = null,
        Action<string>? beforeRecoverySaveHook = null
    ) =>
        new(
            this.paths,
            reader,
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: validateGitIgnoredAndUntracked ?? ((_, _) => { }),
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2),
            beforeReplaceHook: beforeReplaceHook,
            beforeRecoverySaveHook: beforeRecoverySaveHook
        );

    private (byte[] OldBytes, byte[] NewBytes) SeedReadyOldAndNew()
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
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var newBytes = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId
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

    private sealed class RestoreFakeReader(string registryDirectory) : IActualResultGetReader
    {
        private readonly string registryDirectory = registryDirectory;
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

        public Action<string, int>? OnValidateCall { get; set; }

        public int CountFor(string generation) =>
            this.counts.TryGetValue(generation, out var count) ? count : 0;

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var next = this.CountFor(settings.Generation) + 1;
            this.counts[settings.Generation] = next;
            this.OnValidateCall?.Invoke(settings.Generation, next);

            var entry =
                ReadDatabaseRegistry.FindEntry(this.registryDirectory, settings.Generation)
                ?? throw new InvalidOperationException("Missing synthetic registry entry.");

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
