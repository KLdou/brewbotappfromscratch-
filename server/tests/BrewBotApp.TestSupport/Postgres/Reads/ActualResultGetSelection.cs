using System.Net.Sockets;
using System.Security.Authentication;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ActualResultGetSelection : IActualResultGetSelection
{
    private readonly ActualResultGetPaths paths;
    private readonly IActualResultGetReader reader;
    private readonly Func<string, EnvironmentVariableTarget, string?>? getEnvVar;
    private readonly Action<string, string>? validateGitIgnoredAndUntracked;
    private readonly Func<string, ReadTestDatabaseSettings>? loadEffectiveReader;
    private readonly TimeSpan lockTimeout;
    private readonly Action<string>? beforeReplaceHook;
    private readonly Action<string>? beforeRecoverySaveHook;

    internal Action<string>? AfterReplaceBeforeCleanupHook { get; init; }

    public ActualResultGetSelection(
        ActualResultGetPaths paths,
        IActualResultGetReader reader,
        Func<string, EnvironmentVariableTarget, string?>? getEnvVar = null,
        Action<string, string>? validateGitIgnoredAndUntracked = null,
        Func<string, ReadTestDatabaseSettings>? loadEffectiveReader = null,
        TimeSpan? lockTimeout = null,
        Action<string>? beforeReplaceHook = null,
        Action<string>? beforeRecoverySaveHook = null
    )
    {
        this.paths = paths ?? throw new ArgumentNullException(nameof(paths));
        this.reader = reader ?? throw new ArgumentNullException(nameof(reader));
        this.getEnvVar = getEnvVar;
        this.validateGitIgnoredAndUntracked = validateGitIgnoredAndUntracked;
        this.loadEffectiveReader = loadEffectiveReader;
        this.lockTimeout = lockTimeout ?? TimeSpan.FromSeconds(30);
        this.beforeReplaceHook = beforeReplaceHook;
        this.beforeRecoverySaveHook = beforeRecoverySaveHook;
    }

    public async Task<ActualResultGetSelectionResult> ActivateAsync(
        CancellationToken cancellationToken = default
    )
    {
        const string operation = "select-actual-results-get:activate";
        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        ActualResultGetGuard.ValidateNoConflictingEnvironmentOverrides(
            this.paths.ActiveSettingsPathA,
            this.getEnvVar
        );

        await using var lifecycleLock = await this.AcquireLockAsync(operation, cancellationToken);

        var predecessorManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var targetManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        var recoveryState = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        ActualResultGetRecovery.ValidateCanProceedForActivate(recoveryState, this.paths);
        ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
            this.paths.RegistryDirectory,
            operation,
            "preflight-registry"
        );

        var targetB = await this.ValidateReaderFileAsync(
            this.paths.TargetSettingsPathB,
            targetManifest,
            operation,
            "validate-b",
            checkEffectiveReader: false,
            cancellationToken
        );

        if (!File.Exists(this.paths.ActiveSettingsPathA))
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-a",
                "ActiveSettingsMissing"
            );
        }

        var activeBytes = await File.ReadAllBytesAsync(
            this.paths.ActiveSettingsPathA,
            cancellationToken
        );
        var activeSha = ActualResultGetGuard.ComputeBytesSha256(activeBytes);

        // Idempotent re-activate when A already points to B and R is intact and valid.
        if (string.Equals(activeSha, targetB.FileSha256, StringComparison.Ordinal))
        {
            var activeAsTarget = await this.ValidateReaderFileAsync(
                this.paths.ActiveSettingsPathA,
                targetManifest,
                operation,
                "verify-active-b",
                checkEffectiveReader: true,
                cancellationToken
            );
            var existingBackup = await this.ValidateReaderFileAsync(
                this.paths.BackupSettingsPathR,
                predecessorManifest,
                operation,
                "verify-backup-r",
                checkEffectiveReader: false,
                cancellationToken
            );
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                existingBackup.RegistryEntry,
                activeAsTarget.RegistryEntry,
                operation,
                "cross-check"
            );
            this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
            EnsureFileBytesMatch(
                this.paths.ActiveSettingsPathA,
                targetB.FileSha256,
                operation,
                "verify-active-b",
                "ActiveModifiedExternally"
            );
            EnsureFileBytesMatch(
                this.paths.TargetSettingsPathB,
                targetB.FileSha256,
                operation,
                "verify-active-b",
                "TargetChangedDuringVerification"
            );
            EnsureFileBytesMatch(
                this.paths.BackupSettingsPathR,
                existingBackup.FileSha256,
                operation,
                "verify-backup-r",
                "BackupChangedDuringVerification"
            );
            ActualResultGetRecovery.Clear(this.paths.RecoveryStatePath);
            return new ActualResultGetSelectionResult(
                ActualResultGetCommands.ActivateSubcommand,
                activeAsTarget.RegistryEntry.Generation,
                existingBackup.RegistryEntry.Generation,
                AlreadyInDesiredState: true,
                TargetBAvailabilityVerified: true
            );
        }

        var sourceA = await this.ValidateReaderFileAsync(
            this.paths.ActiveSettingsPathA,
            predecessorManifest,
            operation,
            "validate-a",
            checkEffectiveReader: true,
            cancellationToken
        );
        ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
            sourceA.RegistryEntry,
            targetB.RegistryEntry,
            operation,
            "cross-check"
        );

        // Backup A -> R without overwriting a foreign file.
        if (File.Exists(this.paths.BackupSettingsPathR))
        {
            var existingRBytes = await File.ReadAllBytesAsync(
                this.paths.BackupSettingsPathR,
                cancellationToken
            );
            var existingRSha = ActualResultGetGuard.ComputeBytesSha256(existingRBytes);
            if (!string.Equals(existingRSha, sourceA.FileSha256, StringComparison.Ordinal))
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "backup-r",
                    "BackupConflict"
                );
            }
        }
        else
        {
            await this.PublishGuardedAsync(
                this.paths.BackupSettingsPathR,
                sourceA.FileBytes,
                expectedCurrentSha256: null,
                requireAbsent: true,
                operation,
                "backup-r",
                "BackupConflict",
                cancellationToken
            );
        }

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                ActualResultGetRecovery.PhaseActivateBackupSaved,
                sourceA.FileSha256,
                targetB.FileSha256,
                sourceA.FileSha256,
                sourceA.RegistryEntry.Generation,
                targetB.RegistryEntry.Generation,
                DateTimeOffset.UtcNow
            )
        );

        // Validate R with the same reader before replacing A.
        var verifiedR = await this.ValidateReaderFileAsync(
            this.paths.BackupSettingsPathR,
            predecessorManifest,
            operation,
            "validate-r",
            checkEffectiveReader: false,
            cancellationToken
        );
        if (!string.Equals(verifiedR.FileSha256, sourceA.FileSha256, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-r",
                "BackupByteMismatch"
            );
        }

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                ActualResultGetRecovery.PhaseActivateReplacingA,
                sourceA.FileSha256,
                targetB.FileSha256,
                verifiedR.FileSha256,
                sourceA.RegistryEntry.Generation,
                targetB.RegistryEntry.Generation,
                DateTimeOffset.UtcNow
            )
        );

        this.beforeReplaceHook?.Invoke(ActualResultGetRecovery.PhaseActivateReplacingA);

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            this.paths.TargetSettingsPathB,
            targetB.FileSha256,
            operation,
            "replace-a",
            "TargetChangedBeforeReplace"
        );
        EnsureFileBytesMatch(
            this.paths.BackupSettingsPathR,
            verifiedR.FileSha256,
            operation,
            "replace-a",
            "BackupChangedBeforeReplace"
        );

        await this.ReplaceActiveAndAdvancePhaseAsync(
            operation,
            targetBytes: targetB.FileBytes,
            targetBytesSha: targetB.FileSha256,
            sourceASha: sourceA.FileSha256,
            expectedBSha: targetB.FileSha256,
            expectedRSha: verifiedR.FileSha256,
            oldGeneration: sourceA.RegistryEntry.Generation,
            newGeneration: targetB.RegistryEntry.Generation,
            verifyingPhase: ActualResultGetRecovery.PhaseActivateVerifyingA,
            cancellationToken
        );

        await this.VerifyAndRestoreAfterReplaceAsync(
            operation,
            targetManifest,
            publishedBytesSha: targetB.FileSha256,
            restoreSourceBytes: verifiedR.FileBytes,
            expectedBSha: targetB.FileSha256,
            expectedRSha: verifiedR.FileSha256,
            sourceASha: sourceA.FileSha256,
            oldGeneration: sourceA.RegistryEntry.Generation,
            newGeneration: targetB.RegistryEntry.Generation,
            restoreFailedPhase: ActualResultGetRecovery.PhaseActivateRestoreFailed,
            checkBackupFirst: false,
            cancellationToken
        );

        return new ActualResultGetSelectionResult(
            ActualResultGetCommands.ActivateSubcommand,
            targetB.RegistryEntry.Generation,
            verifiedR.RegistryEntry.Generation,
            AlreadyInDesiredState: false,
            TargetBAvailabilityVerified: true
        );
    }

    public async Task<ActualResultGetSelectionResult> RollbackAsync(
        CancellationToken cancellationToken = default
    )
    {
        const string operation = "select-actual-results-get:rollback";
        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        ActualResultGetGuard.ValidateNoConflictingEnvironmentOverrides(
            this.paths.ActiveSettingsPathA,
            this.getEnvVar
        );

        await using var lifecycleLock = await this.AcquireLockAsync(operation, cancellationToken);

        var predecessorManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var targetManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        var recoveryState = ActualResultGetRecovery.LoadWithSha256(
            this.paths.RecoveryStatePath,
            out var initialRecoverySha
        );
        ActualResultGetRecovery.ValidateCanProceedForRollback(recoveryState, this.paths);
        ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
            this.paths.RegistryDirectory,
            operation,
            "preflight-registry"
        );

        // Invalid or missing R always blocks rollback.
        ActualResultGetValidatedReader verifiedR;
        try
        {
            verifiedR = await this.ValidateReaderFileAsync(
                this.paths.BackupSettingsPathR,
                predecessorManifest,
                operation,
                "validate-r",
                checkEffectiveReader: false,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-r",
                "BackupValidationFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        if (!File.Exists(this.paths.ActiveSettingsPathA))
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-a",
                "ActiveSettingsMissing"
            );
        }

        var activeBytes = await File.ReadAllBytesAsync(
            this.paths.ActiveSettingsPathA,
            cancellationToken
        );
        var activeSha = ActualResultGetGuard.ComputeBytesSha256(activeBytes);

        // Idempotent repeat when A already matches verified R.
        if (string.Equals(activeSha, verifiedR.FileSha256, StringComparison.Ordinal))
        {
            _ = await this.ValidateReaderFileAsync(
                this.paths.ActiveSettingsPathA,
                predecessorManifest,
                operation,
                "verify-active-r",
                checkEffectiveReader: true,
                cancellationToken
            );
            this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
            EnsureFileBytesMatch(
                this.paths.ActiveSettingsPathA,
                verifiedR.FileSha256,
                operation,
                "verify-active-r",
                "ActiveModifiedExternally"
            );
            EnsureFileBytesMatch(
                this.paths.BackupSettingsPathR,
                verifiedR.FileSha256,
                operation,
                "verify-active-r",
                "BackupChangedDuringVerification"
            );

            if (recoveryState is not null)
            {
                this.RevalidateInterruptedRollbackEvidenceBeforeClear(
                    recoveryState,
                    initialRecoverySha!,
                    verifiedR,
                    predecessorManifest,
                    targetManifest,
                    operation
                );
                ActualResultGetRecovery.Clear(this.paths.RecoveryStatePath);
            }
            else if (File.Exists(this.paths.RecoveryStatePath))
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "verify-active-r",
                    "UnresolvedRecoveryState"
                );
            }

            return new ActualResultGetSelectionResult(
                ActualResultGetCommands.RollbackSubcommand,
                verifiedR.RegistryEntry.Generation,
                verifiedR.RegistryEntry.Generation,
                AlreadyInDesiredState: true,
                TargetBAvailabilityVerified: false
            );
        }

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        if (!File.Exists(this.paths.TargetSettingsPathB))
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-b",
                "TargetSettingsMissing"
            );
        }

        var targetBBytes = await File.ReadAllBytesAsync(
            this.paths.TargetSettingsPathB,
            cancellationToken
        );
        var targetBSha = ActualResultGetGuard.ComputeBytesSha256(targetBBytes);

        // Refuse to touch an arbitrary third generation in A.
        if (!string.Equals(activeSha, targetBSha, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-a",
                "ActiveDoesNotMatchTarget"
            );
        }

        var targetBSettings = ActualResultGetGuard.LoadExplicitSettings(
            this.paths.TargetSettingsPathB,
            operation,
            "validate-b"
        );
        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            this.paths.TargetSettingsPathB,
            targetBSha,
            operation,
            "validate-b",
            "SettingsFileChangedDuringValidation"
        );
        var targetBEntry = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
            this.paths.RegistryDirectory,
            targetBSettings,
            targetManifest,
            operation,
            "validate-b"
        );
        ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
            verifiedR.RegistryEntry,
            targetBEntry,
            operation,
            "cross-check"
        );

        var targetBAvailable = false;
        try
        {
            var liveB = await this.reader.ValidateAsync(
                targetBSettings,
                targetManifest,
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                targetBSettings,
                targetBEntry,
                liveB,
                targetManifest,
                operation,
                "validate-b-live"
            );
            targetBAvailable = true;
        }
        catch (Exception ex) when (IsAvailabilityFailure(ex))
        {
            targetBAvailable = false;
        }
        catch (ActualResultGetOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                "validate-b-live",
                "LiveValidationFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            this.paths.TargetSettingsPathB,
            targetBSha,
            operation,
            "validate-b-live",
            "SettingsFileChangedDuringValidation"
        );
        EnsureFileBytesMatch(
            this.paths.BackupSettingsPathR,
            verifiedR.FileSha256,
            operation,
            "validate-b-live",
            "BackupChangedDuringVerification"
        );
        EnsureFileBytesMatch(
            this.paths.ActiveSettingsPathA,
            targetBSha,
            operation,
            "validate-b-live",
            "ActiveModifiedExternally"
        );

        ActualResultGetRecovery.Save(
            this.paths.RecoveryStatePath,
            new ActualResultGetRecoveryState(
                ActualResultGetCommands.SelectCommand,
                ActualResultGetRecovery.PhaseRollbackReplacingA,
                targetBSha,
                targetBSha,
                verifiedR.FileSha256,
                verifiedR.RegistryEntry.Generation,
                targetBEntry.Generation,
                DateTimeOffset.UtcNow
            )
        );

        this.beforeReplaceHook?.Invoke(ActualResultGetRecovery.PhaseRollbackReplacingA);

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            this.paths.BackupSettingsPathR,
            verifiedR.FileSha256,
            operation,
            "replace-a",
            "BackupChangedBeforeReplace"
        );
        EnsureFileBytesMatch(
            this.paths.TargetSettingsPathB,
            targetBSha,
            operation,
            "replace-a",
            "TargetChangedBeforeReplace"
        );

        await this.ReplaceActiveAndAdvancePhaseAsync(
            operation,
            targetBytes: verifiedR.FileBytes,
            targetBytesSha: verifiedR.FileSha256,
            sourceASha: targetBSha,
            expectedBSha: targetBSha,
            expectedRSha: verifiedR.FileSha256,
            oldGeneration: verifiedR.RegistryEntry.Generation,
            newGeneration: targetBEntry.Generation,
            verifyingPhase: ActualResultGetRecovery.PhaseRollbackVerifyingA,
            cancellationToken
        );

        await this.VerifyAndRestoreAfterReplaceAsync(
            operation,
            predecessorManifest,
            publishedBytesSha: verifiedR.FileSha256,
            restoreSourceBytes: targetBBytes,
            expectedBSha: targetBSha,
            expectedRSha: verifiedR.FileSha256,
            sourceASha: targetBSha,
            oldGeneration: verifiedR.RegistryEntry.Generation,
            newGeneration: targetBEntry.Generation,
            restoreFailedPhase: ActualResultGetRecovery.PhaseRollbackRestoreFailed,
            checkBackupFirst: true,
            cancellationToken
        );

        return new ActualResultGetSelectionResult(
            ActualResultGetCommands.RollbackSubcommand,
            verifiedR.RegistryEntry.Generation,
            verifiedR.RegistryEntry.Generation,
            AlreadyInDesiredState: false,
            TargetBAvailabilityVerified: targetBAvailable
        );
    }

    private async Task ReplaceActiveAndAdvancePhaseAsync(
        string operation,
        byte[] targetBytes,
        string targetBytesSha,
        string sourceASha,
        string expectedBSha,
        string expectedRSha,
        string oldGeneration,
        string newGeneration,
        string verifyingPhase,
        CancellationToken cancellationToken
    )
    {
        var replaceCompleted = false;
        try
        {
            await this.PublishGuardedAsync(
                this.paths.ActiveSettingsPathA,
                targetBytes,
                expectedCurrentSha256: sourceASha,
                requireAbsent: false,
                operation,
                "replace-a",
                "SourceChangedBeforeReplace",
                cancellationToken
            );
            replaceCompleted = true;

            this.beforeRecoverySaveHook?.Invoke(verifyingPhase);
            ActualResultGetRecovery.Save(
                this.paths.RecoveryStatePath,
                new ActualResultGetRecoveryState(
                    ActualResultGetCommands.SelectCommand,
                    verifyingPhase,
                    sourceASha,
                    expectedBSha,
                    expectedRSha,
                    oldGeneration,
                    newGeneration,
                    DateTimeOffset.UtcNow
                )
            );
        }
        catch (Exception ex)
        {
            var sqlState = ActualResultGetOperationException.TryExtractSqlState(ex);
            try
            {
                this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
            }
            catch (Exception pathEx)
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "replace-a",
                    "ReplaceOutcomeUnconfirmed",
                    sqlState ?? ActualResultGetOperationException.TryExtractSqlState(pathEx),
                    ex
                );
            }

            TryReadFileSha256(
                this.paths.ActiveSettingsPathA,
                out var currentASha,
                out var activeReadError
            );
            if (activeReadError || currentASha is null)
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "replace-a",
                    "ReplaceOutcomeUnconfirmed",
                    sqlState,
                    ex
                );
            }

            if (string.Equals(currentASha, sourceASha, StringComparison.Ordinal))
            {
                if (ex is ActualResultGetOperationException opEx)
                {
                    throw opEx;
                }

                if (ex is OperationCanceledException)
                {
                    throw;
                }

                throw new ActualResultGetOperationException(
                    operation,
                    "replace-a",
                    "ReplaceNotApplied",
                    sqlState,
                    ex
                );
            }

            if (string.Equals(currentASha, targetBytesSha, StringComparison.Ordinal))
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "replace-a",
                    "ReplacedPendingVerification",
                    sqlState,
                    ex
                );
            }

            if (
                !replaceCompleted
                && ex
                    is ActualResultGetOperationException
                    {
                        FailureKind: "SourceChangedBeforeReplace",
                        InnerException: InvalidOperationException innerEx,
                    } sourceChangedEx
                && innerEx.Message.Contains(
                    "changed between verification and guarded replacement",
                    StringComparison.Ordinal
                )
            )
            {
                throw sourceChangedEx;
            }

            throw new ActualResultGetOperationException(
                operation,
                "replace-a",
                "ActiveModifiedExternally",
                sqlState,
                ex
            );
        }
    }

    private void RevalidateInterruptedRollbackEvidenceBeforeClear(
        ActualResultGetRecoveryState initialRecoveryState,
        string initialRecoverySha,
        ActualResultGetValidatedReader verifiedR,
        ReadDatabaseManifest predecessorManifest,
        ReadDatabaseManifest targetManifest,
        string operation
    )
    {
        const string stage = "verify-active-r";
        var currentRecoveryState = ActualResultGetRecovery.LoadWithSha256(
            this.paths.RecoveryStatePath,
            out var currentRecoverySha
        );
        if (
            currentRecoveryState is null
            || !string.Equals(currentRecoverySha, initialRecoverySha, StringComparison.Ordinal)
            || !Equals(currentRecoveryState, initialRecoveryState)
        )
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "UnresolvedRecoveryState"
            );
        }

        ActualResultGetRecovery.ValidateCanProceedForRollback(initialRecoveryState, this.paths);

        if (
            !string.Equals(
                verifiedR.FileSha256,
                initialRecoveryState.BackupRSha256,
                StringComparison.Ordinal
            )
            || !string.Equals(
                verifiedR.RegistryEntry.Generation,
                initialRecoveryState.OldGeneration,
                StringComparison.Ordinal
            )
        )
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "UnresolvedRecoveryState"
            );
        }

        ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
            this.paths.RegistryDirectory,
            operation,
            stage
        );

        var targetBSettings = ActualResultGetGuard.LoadExplicitSettings(
            this.paths.TargetSettingsPathB,
            operation,
            stage
        );
        var targetBEntry = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
            this.paths.RegistryDirectory,
            targetBSettings,
            targetManifest,
            operation,
            stage
        );
        var currentREntry = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
            this.paths.RegistryDirectory,
            verifiedR.Settings,
            predecessorManifest,
            operation,
            stage
        );
        ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
            currentREntry,
            targetBEntry,
            operation,
            stage
        );

        if (
            !string.Equals(
                currentREntry.Generation,
                initialRecoveryState.OldGeneration,
                StringComparison.Ordinal
            )
            || !string.Equals(
                targetBEntry.Generation,
                initialRecoveryState.NewGeneration,
                StringComparison.Ordinal
            )
        )
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "UnresolvedRecoveryState"
            );
        }

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            this.paths.ActiveSettingsPathA,
            initialRecoveryState.BackupRSha256!,
            operation,
            stage,
            "ActiveModifiedExternally"
        );
        EnsureFileBytesMatch(
            this.paths.BackupSettingsPathR,
            initialRecoveryState.BackupRSha256!,
            operation,
            stage,
            "BackupChangedDuringVerification"
        );
        EnsureFileBytesMatch(
            this.paths.TargetSettingsPathB,
            initialRecoveryState.TargetBSha256!,
            operation,
            stage,
            "TargetChangedDuringVerification"
        );
        EnsureFileBytesMatch(
            this.paths.RecoveryStatePath,
            initialRecoverySha,
            operation,
            stage,
            "UnresolvedRecoveryState"
        );
    }

    private async Task VerifyAndRestoreAfterReplaceAsync(
        string operation,
        ReadDatabaseManifest expectedManifest,
        string publishedBytesSha,
        byte[] restoreSourceBytes,
        string expectedBSha,
        string expectedRSha,
        string sourceASha,
        string oldGeneration,
        string newGeneration,
        string restoreFailedPhase,
        bool checkBackupFirst,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var finalA = await this.ValidateReaderFileAsync(
                this.paths.ActiveSettingsPathA,
                expectedManifest,
                operation,
                "verify-a",
                checkEffectiveReader: true,
                cancellationToken
            );
            if (!string.Equals(finalA.FileSha256, publishedBytesSha, StringComparison.Ordinal))
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "verify-a",
                    "PostReplaceVerificationFailed"
                );
            }

            this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
            EnsureFileBytesMatch(
                this.paths.ActiveSettingsPathA,
                publishedBytesSha,
                operation,
                "verify-a",
                "ActiveModifiedExternally"
            );

            var auxiliaryConflict = this.DetectAuxiliaryConflictKind(
                expectedBSha,
                expectedRSha,
                checkBackupFirst
            );
            if (auxiliaryConflict is not null)
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "verify-a",
                    auxiliaryConflict
                );
            }
        }
        catch (Exception verifyEx)
        {
            var sqlState = ActualResultGetOperationException.TryExtractSqlState(verifyEx);
            var auxiliaryConflict = verifyEx
                is ActualResultGetOperationException
                {
                    FailureKind: "BackupChangedDuringVerification"
                        or "TargetChangedDuringVerification",
                } auxEx
                ? auxEx.FailureKind
                : this.DetectAuxiliaryConflictKind(expectedBSha, expectedRSha, checkBackupFirst);
            var primaryFailureKind = auxiliaryConflict ?? "PostReplaceVerificationFailed";
            var restoreSourceSha = ActualResultGetGuard.ComputeBytesSha256(restoreSourceBytes);
            TryReadFileSha256(
                this.paths.ActiveSettingsPathA,
                out var currentASha,
                out var activeReadError
            );

            // Persist manual-only restore intent BEFORE branching or attempting compensation so
            // interruption before or after replace cannot silently reselect A on retry.
            var restoreIntentSaved = this.TrySaveRestoreIntent(
                restoreFailedPhase,
                sourceASha,
                expectedBSha,
                expectedRSha,
                oldGeneration,
                newGeneration,
                out var saveError
            );

            if (activeReadError)
            {
                throw new ActualResultGetOperationException(
                    operation,
                    "restore-a",
                    primaryFailureKind,
                    sqlState,
                    verifyEx,
                    ActualResultGetCompensationOutcomes.Unconfirmed,
                    auxiliaryConflict
                );
            }

            if (string.Equals(currentASha, publishedBytesSha, StringComparison.Ordinal))
            {
                if (!restoreIntentSaved)
                {
                    throw new ActualResultGetOperationException(
                        operation,
                        "restore-a",
                        primaryFailureKind,
                        sqlState
                            ?? (
                                saveError is null
                                    ? null
                                    : ActualResultGetOperationException.TryExtractSqlState(
                                        saveError
                                    )
                            ),
                        verifyEx,
                        ActualResultGetCompensationOutcomes.Unconfirmed
                    );
                }

                try
                {
                    this.beforeReplaceHook?.Invoke(restoreFailedPhase);
                    this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
                    await this.PublishGuardedAsync(
                        this.paths.ActiveSettingsPathA,
                        restoreSourceBytes,
                        expectedCurrentSha256: publishedBytesSha,
                        requireAbsent: false,
                        operation,
                        "restore-a",
                        "RestoreFailed",
                        CancellationToken.None
                    );
                }
                catch (Exception restoreEx)
                {
                    TryReadFileSha256(
                        this.paths.ActiveSettingsPathA,
                        out var postAttemptASha,
                        out var postReadError
                    );
                    var compensationOutcome =
                        postReadError ? ActualResultGetCompensationOutcomes.Unconfirmed
                        : !string.Equals(
                            postAttemptASha,
                            publishedBytesSha,
                            StringComparison.Ordinal
                        )
                        && !string.Equals(
                            postAttemptASha,
                            restoreSourceSha,
                            StringComparison.Ordinal
                        )
                            ? ActualResultGetCompensationOutcomes.SkippedExternalA
                        : ActualResultGetCompensationOutcomes.WriteFailed;

                    throw new ActualResultGetOperationException(
                        operation,
                        "restore-a",
                        primaryFailureKind,
                        sqlState ?? ActualResultGetOperationException.TryExtractSqlState(restoreEx),
                        verifyEx,
                        compensationOutcome
                    );
                }

                if (!FileBytesMatch(this.paths.ActiveSettingsPathA, restoreSourceSha))
                {
                    throw new ActualResultGetOperationException(
                        operation,
                        "restore-a",
                        primaryFailureKind,
                        sqlState,
                        verifyEx,
                        ActualResultGetCompensationOutcomes.WriteFailed
                    );
                }

                if (auxiliaryConflict is not null)
                {
                    throw new ActualResultGetOperationException(
                        operation,
                        "verify-a",
                        auxiliaryConflict,
                        sqlState,
                        verifyEx,
                        ActualResultGetCompensationOutcomes.Restored
                    );
                }

                ActualResultGetRecovery.Clear(this.paths.RecoveryStatePath);
                throw new ActualResultGetOperationException(
                    operation,
                    "verify-a",
                    "PostReplaceVerificationFailed",
                    sqlState,
                    verifyEx,
                    ActualResultGetCompensationOutcomes.Restored
                );
            }

            throw new ActualResultGetOperationException(
                operation,
                "restore-a",
                "ActiveModifiedExternally",
                sqlState,
                verifyEx,
                restoreIntentSaved
                    ? ActualResultGetCompensationOutcomes.SkippedExternalA
                    : ActualResultGetCompensationOutcomes.Unconfirmed,
                auxiliaryConflict
            );
        }

        ActualResultGetRecovery.Clear(this.paths.RecoveryStatePath);
    }

    private bool TrySaveRestoreIntent(
        string restoreFailedPhase,
        string sourceASha,
        string expectedBSha,
        string expectedRSha,
        string oldGeneration,
        string newGeneration,
        out Exception? saveError
    )
    {
        try
        {
            this.beforeRecoverySaveHook?.Invoke(restoreFailedPhase);
            ActualResultGetRecovery.Save(
                this.paths.RecoveryStatePath,
                new ActualResultGetRecoveryState(
                    ActualResultGetCommands.SelectCommand,
                    restoreFailedPhase,
                    sourceASha,
                    expectedBSha,
                    expectedRSha,
                    oldGeneration,
                    newGeneration,
                    DateTimeOffset.UtcNow
                )
            );
            saveError = null;
            return true;
        }
        catch (Exception ex)
        {
            saveError = ex;
            return false;
        }
    }

    private string? DetectAuxiliaryConflictKind(
        string expectedBSha,
        string expectedRSha,
        bool checkBackupFirst
    )
    {
        if (checkBackupFirst)
        {
            if (!FileBytesMatch(this.paths.BackupSettingsPathR, expectedRSha))
            {
                return "BackupChangedDuringVerification";
            }

            if (!FileBytesMatch(this.paths.TargetSettingsPathB, expectedBSha))
            {
                return "TargetChangedDuringVerification";
            }

            return null;
        }

        if (!FileBytesMatch(this.paths.TargetSettingsPathB, expectedBSha))
        {
            return "TargetChangedDuringVerification";
        }

        if (!FileBytesMatch(this.paths.BackupSettingsPathR, expectedRSha))
        {
            return "BackupChangedDuringVerification";
        }

        return null;
    }

    private static bool FileBytesMatch(string filePath, string expectedSha256)
    {
        var currentSha = TryComputeFileSha256(filePath);
        return string.Equals(currentSha, expectedSha256, StringComparison.Ordinal);
    }

    private static string? TryComputeFileSha256(string filePath)
    {
        TryReadFileSha256(filePath, out var sha256, out _);
        return sha256;
    }

    private static void TryReadFileSha256(string filePath, out string? sha256, out bool readError)
    {
        sha256 = null;
        readError = false;
        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            sha256 = ActualResultGetGuard.ComputeBytesSha256(File.ReadAllBytes(filePath));
        }
        catch (IOException)
        {
            readError = true;
        }
        catch (UnauthorizedAccessException)
        {
            readError = true;
        }
    }

    private async Task<ReadLifecycleLock> AcquireLockAsync(
        string operation,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await ReadLifecycleLock.AcquireAsync(
                this.paths.RegistryDirectory,
                this.lockTimeout,
                cancellationToken
            );
        }
        catch (TimeoutException ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                "lock",
                "LockContention",
                null,
                ex
            );
        }
    }

    private async Task<ActualResultGetValidatedReader> ValidateReaderFileAsync(
        string filePath,
        ReadDatabaseManifest expectedManifest,
        string operation,
        string stage,
        bool checkEffectiveReader,
        CancellationToken cancellationToken
    )
    {
        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        if (!File.Exists(filePath))
        {
            throw new ActualResultGetOperationException(operation, stage, "SettingsFileMissing");
        }

        var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        var sha = ActualResultGetGuard.ComputeBytesSha256(bytes);
        var settings = ActualResultGetGuard.LoadExplicitSettings(filePath, operation, stage);
        if (checkEffectiveReader)
        {
            ActualResultGetGuard.VerifyEffectiveReaderMatchesExplicit(
                filePath,
                settings,
                this.loadEffectiveReader
            );
        }

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            filePath,
            sha,
            operation,
            stage,
            "SettingsFileChangedDuringValidation"
        );

        var entry = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
            this.paths.RegistryDirectory,
            settings,
            expectedManifest,
            operation,
            stage
        );

        ReadDatabaseIdentity liveIdentity;
        try
        {
            liveIdentity = await this.reader.ValidateAsync(
                settings,
                expectedManifest,
                cancellationToken
            );
        }
        catch (ActualResultGetOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "LiveValidationFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        ActualResultGetGuard.ValidateLiveIdentityMatches(
            settings,
            entry,
            liveIdentity,
            expectedManifest,
            operation,
            stage
        );

        this.paths.ValidateAll(false, this.validateGitIgnoredAndUntracked);
        EnsureFileBytesMatch(
            filePath,
            sha,
            operation,
            stage,
            "SettingsFileChangedDuringValidation"
        );

        return new ActualResultGetValidatedReader(settings, entry, liveIdentity, bytes, sha);
    }

    private async Task PublishGuardedAsync(
        string targetPath,
        byte[] exactBytes,
        string? expectedCurrentSha256,
        bool requireAbsent,
        string operation,
        string stage,
        string failureKind,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await ReadSettingsPublisher.PublishExactBytesAsync(
                targetPath,
                exactBytes,
                expectedCurrentSha256,
                requireAbsent,
                this.paths.RepositoryRoot,
                this.validateGitIgnoredAndUntracked is null
                    ? null
                    : (path, root) => this.validateGitIgnoredAndUntracked(path, root),
                afterReplaceBeforeCleanup: string.Equals(
                    targetPath,
                    this.paths.ActiveSettingsPathA,
                    StringComparison.Ordinal
                ) && string.Equals(stage, "replace-a", StringComparison.Ordinal)
                    ? this.AfterReplaceBeforeCleanupHook
                    : null,
                cancellationToken
            );
        }
        catch (ActualResultGetOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                failureKind,
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }
    }

    private static void EnsureFileBytesMatch(
        string filePath,
        string expectedSha256,
        string operation,
        string stage,
        string failureKind
    )
    {
        var currentSha = TryComputeFileSha256(filePath);
        if (!string.Equals(currentSha, expectedSha256, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(operation, stage, failureKind);
        }
    }

    private static bool IsAvailabilityFailure(Exception exception)
    {
        var hasTransportCause = false;
        var hasNpgsqlContext = false;
        var hasEndOfStream = false;
        var stack = new Stack<Exception>();
        var visited = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        stack.Push(exception);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!visited.Add(current))
            {
                continue;
            }

            if (
                current
                is PostgresException
                    or OperationCanceledException
                    or ActualResultGetOperationException
                    or AuthenticationException
                    or UnauthorizedAccessException
            )
            {
                return false;
            }

            if (current is NpgsqlException)
            {
                hasNpgsqlContext = true;
            }

            if (current is SocketException or TimeoutException)
            {
                hasTransportCause = true;
            }
            else if (current is EndOfStreamException)
            {
                hasEndOfStream = true;
            }

            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    stack.Push(inner);
                }
            }

            if (current.InnerException is not null)
            {
                stack.Push(current.InnerException);
            }
        }

        return hasTransportCause || (hasNpgsqlContext && hasEndOfStream);
    }
}
