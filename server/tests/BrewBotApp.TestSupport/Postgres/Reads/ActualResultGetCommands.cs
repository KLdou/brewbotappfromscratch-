using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class ActualResultGetCommands
{
    public const string PrepareCommand = "prepare-actual-results-get";
    public const string SelectCommand = "select-actual-results-get";
    public const string ActivateSubcommand = "activate";
    public const string RollbackSubcommand = "rollback";

    public static async Task<int> RunPrepareAsync(
        string[] args,
        Func<string, CancellationToken, Task<ActualResultGetPrepareResult>>? executePrepare = null,
        TextWriter? stdout = null,
        TextWriter? stderr = null,
        CancellationToken cancellationToken = default
    )
    {
        var outWriter = stdout ?? Console.Out;
        var errWriter = stderr ?? Console.Error;

        if (!TryParsePrepareArgs(args, out var envFile))
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    PrepareCommand,
                    "arguments",
                    "InvalidArguments"
                )
            );
            return 2;
        }

        try
        {
            var runner = executePrepare ?? DefaultExecutePrepareAsync;
            var result = await runner(envFile!, cancellationToken);
            await outWriter.WriteLineAsync(
                $"operation={PrepareCommand} stage=completed profile={ActualResultGetSnapshot.TargetProfileId} schema={result.SchemaSha256} fixture={result.FixtureSha256} reused={result.ReusedExisting} verified=true"
            );
            return 0;
        }
        catch (ActualResultGetOperationException ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    ex.Operation,
                    ex.Stage,
                    ex.FailureKind,
                    ex.SqlState,
                    ex.CompensationOutcome,
                    ex.AuxiliaryConflict
                )
            );
            return 1;
        }
        catch (Exception ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    PrepareCommand,
                    "execute",
                    "OperationFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex)
                )
            );
            return 1;
        }
    }

    public static async Task<int> RunSelectAsync(
        string[] args,
        Func<IActualResultGetSelection>? createSelection = null,
        TextWriter? stdout = null,
        TextWriter? stderr = null,
        CancellationToken cancellationToken = default
    )
    {
        var outWriter = stdout ?? Console.Out;
        var errWriter = stderr ?? Console.Error;

        if (!TryParseSelectArgs(args, out var action))
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    SelectCommand,
                    "arguments",
                    "InvalidArguments"
                )
            );
            return 2;
        }

        try
        {
            var factory =
                createSelection
                ?? (
                    () =>
                        new ActualResultGetSelection(
                            ActualResultGetPaths.ForRepositoryRoot(
                                ActualResultGetPaths.FindRepositoryRoot()
                            ),
                            new ActualResultGetReader()
                        )
                );
            var selection = factory();
            var result =
                action == ActivateSubcommand
                    ? await selection.ActivateAsync(cancellationToken)
                    : await selection.RollbackAsync(cancellationToken);

            var activeProfile =
                action == ActivateSubcommand
                    ? ActualResultGetSnapshot.TargetProfileId
                    : ActualResultGetSnapshot.PredecessorProfileId;
            var activeSchema =
                action == ActivateSubcommand
                    ? ActualResultGetSnapshot.TargetSchemaSha256
                    : ActualResultGetSnapshot.PredecessorSchemaSha256;
            var activeFixture =
                action == ActivateSubcommand
                    ? ActualResultGetSnapshot.TargetFixtureSha256
                    : ActualResultGetSnapshot.PredecessorFixtureSha256;

            await outWriter.WriteLineAsync(
                $"operation={SelectCommand}:{result.Action} stage=completed activeProfile={activeProfile} backupProfile={ActualResultGetSnapshot.PredecessorProfileId} schema={activeSchema} fixture={activeFixture} alreadyInDesiredState={result.AlreadyInDesiredState} targetBAvailabilityVerified={result.TargetBAvailabilityVerified} verified=true"
            );
            return 0;
        }
        catch (ActualResultGetOperationException ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    ex.Operation,
                    ex.Stage,
                    ex.FailureKind,
                    ex.SqlState,
                    ex.CompensationOutcome,
                    ex.AuxiliaryConflict
                )
            );
            return 1;
        }
        catch (Exception ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    $"{SelectCommand}:{action}",
                    "execute",
                    "OperationFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex)
                )
            );
            return 1;
        }
    }

    public static async Task<ActualResultGetPrepareResult> ExecutePrepareAsync(
        ActualResultGetPaths paths,
        string requestedEnvFile,
        IActualResultGetReader reader,
        IActualResultGetSeed seed,
        Func<
            TestDatabaseSettings,
            ReadDatabaseManifest,
            string,
            string,
            string,
            CancellationToken,
            Task<ReadDatabaseIdentity>
        > provisionNewGeneration,
        Func<string, EnvironmentVariableTarget, string?>? getEnvVar = null,
        Action<string, string>? validateGitIgnoredAndUntracked = null,
        Func<string, ReadTestDatabaseSettings>? loadEffectiveReader = null,
        Func<IEnumerable<string>>? getAssemblyMigrations = null,
        TimeSpan? lockTimeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(provisionNewGeneration);

        paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
        paths.ValidateAdminEnvPath(requestedEnvFile, validateGitIgnoredAndUntracked);
        ActualResultGetGuard.ValidateNoConflictingEnvironmentOverrides(
            paths.ActiveSettingsPathA,
            getEnvVar
        );

        TestDatabaseSettings adminSettings;
        try
        {
            // Explicitly use ONLY the root ignored .env file, never environment overrides.
            adminSettings = TestDatabaseSettings.FromSources(null, null, paths.AdminEnvFilePath);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                "load-admin-env",
                "InvalidAdminSettings",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        ReadLifecycleLock lifecycleLock;
        try
        {
            lifecycleLock = await ReadLifecycleLock.AcquireAsync(
                paths.RegistryDirectory,
                lockTimeout ?? TimeSpan.FromSeconds(30),
                cancellationToken
            );
        }
        catch (TimeoutException ex)
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                "lock",
                "LockContention",
                null,
                ex
            );
        }

        await using (lifecycleLock)
        {
            var predecessorManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
            var targetManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
            var migrationsProvider = getAssemblyMigrations ?? GetLocalAssemblyMigrations;
            seed.VerifyAssemblyMigrations(migrationsProvider());

            var recoveryState = ActualResultGetRecovery.Load(paths.RecoveryStatePath);
            ActualResultGetRecovery.ValidateCanProceedForPrepare(recoveryState, paths);
            ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
                paths.RegistryDirectory,
                PrepareCommand,
                "preflight-registry"
            );

            // Require valid A with predecessor profile (inventory-history-v1).
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            if (!File.Exists(paths.ActiveSettingsPathA))
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "validate-a",
                    "ActiveSettingsMissing"
                );
            }

            var aBytesBefore = await File.ReadAllBytesAsync(
                paths.ActiveSettingsPathA,
                cancellationToken
            );
            var aSha = ActualResultGetGuard.ComputeBytesSha256(aBytesBefore);
            var settingsA = ActualResultGetGuard.LoadExplicitSettings(
                paths.ActiveSettingsPathA,
                PrepareCommand,
                "validate-a"
            );
            ActualResultGetGuard.VerifyEffectiveReaderMatchesExplicit(
                paths.ActiveSettingsPathA,
                settingsA,
                loadEffectiveReader
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);
            var entryA = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                settingsA,
                predecessorManifest,
                PrepareCommand,
                "validate-a"
            );
            var liveA = await ValidateLiveSafeAsync(
                reader,
                settingsA,
                predecessorManifest,
                PrepareCommand,
                "validate-a",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                settingsA,
                entryA,
                liveA,
                predecessorManifest,
                PrepareCommand,
                "validate-a"
            );

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);

            // Ensure no conflicting R exists.
            string? backupRShaAtStart = null;
            if (File.Exists(paths.BackupSettingsPathR))
            {
                var rBytes = await File.ReadAllBytesAsync(
                    paths.BackupSettingsPathR,
                    cancellationToken
                );
                var rSha = ActualResultGetGuard.ComputeBytesSha256(rBytes);
                if (!string.Equals(rSha, aSha, StringComparison.Ordinal))
                {
                    throw new ActualResultGetOperationException(
                        PrepareCommand,
                        "check-r",
                        "ConflictingBackupFile"
                    );
                }

                backupRShaAtStart = rSha;
            }

            // If B already exists, allow idempotent reuse ONLY if completely valid Ready actual-results-v1;
            // fail closed on any partial/conflicting state without deleting or creating a duplicate.
            if (File.Exists(paths.TargetSettingsPathB))
            {
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                var existingBBytes = await File.ReadAllBytesAsync(
                    paths.TargetSettingsPathB,
                    cancellationToken
                );
                var existingBSha = ActualResultGetGuard.ComputeBytesSha256(existingBBytes);
                var settingsB = ActualResultGetGuard.LoadExplicitSettings(
                    paths.TargetSettingsPathB,
                    PrepareCommand,
                    "validate-existing-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EnsureTargetFileUnchanged(
                    paths.TargetSettingsPathB,
                    existingBSha,
                    "validate-existing-b"
                );
                EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);
                var entryB = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                    paths.RegistryDirectory,
                    settingsB,
                    targetManifest,
                    PrepareCommand,
                    "validate-existing-b"
                );
                ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                    entryA,
                    entryB,
                    PrepareCommand,
                    "validate-existing-b"
                );
                var liveB = await ValidateLiveSafeAsync(
                    reader,
                    settingsB,
                    targetManifest,
                    PrepareCommand,
                    "validate-existing-b",
                    cancellationToken
                );
                ActualResultGetGuard.ValidateLiveIdentityMatches(
                    settingsB,
                    entryB,
                    liveB,
                    targetManifest,
                    PrepareCommand,
                    "validate-existing-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EnsureTargetFileUnchanged(
                    paths.TargetSettingsPathB,
                    existingBSha,
                    "validate-existing-b"
                );
                EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);
                EnsureBackupConsistentDuringPrepare(
                    paths.BackupSettingsPathR,
                    backupRShaAtStart,
                    aSha
                );

                return new ActualResultGetPrepareResult(
                    liveB.DatabaseName,
                    liveB.Generation,
                    liveB.ReaderRoleName,
                    liveB.SchemaSha256,
                    liveB.FixtureSha256,
                    ReusedExisting: true
                );
            }

            // Refuse duplicate creation if registry already contains a Ready target generation without B.
            var existingReadyTargets = ReadDatabaseRegistry
                .LoadEntries(paths.RegistryDirectory)
                .Where(entry =>
                    string.Equals(entry.Stage, "Ready", StringComparison.Ordinal)
                    && entry.CleanedUpAtUtc is null
                    && string.Equals(
                        entry.SchemaSha256,
                        targetManifest.SchemaSha256,
                        StringComparison.OrdinalIgnoreCase
                    )
                    && string.Equals(
                        entry.FixtureSha256,
                        targetManifest.FixtureSha256,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .ToArray();
            if (existingReadyTargets.Length > 0)
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "preflight-registry",
                    "ExistingReadyTargetWithoutSettings"
                );
            }

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);

            var provisioned = await provisionNewGeneration(
                adminSettings,
                targetManifest,
                paths.TargetSettingsPathB,
                paths.RegistryDirectory,
                entryA.ServerIdentity,
                cancellationToken
            );

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);

            // Independently re-validate published B with reader-only SELECT preflight and verify exact identity match.
            if (!File.Exists(paths.TargetSettingsPathB))
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "verify-published-b",
                    "SettingsFileMissing"
                );
            }

            var publishedBBytes = await File.ReadAllBytesAsync(
                paths.TargetSettingsPathB,
                cancellationToken
            );
            var publishedBSha = ActualResultGetGuard.ComputeBytesSha256(publishedBBytes);
            var publishedSettingsB = ActualResultGetGuard.LoadExplicitSettings(
                paths.TargetSettingsPathB,
                PrepareCommand,
                "verify-published-b"
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureTargetFileUnchanged(
                paths.TargetSettingsPathB,
                publishedBSha,
                "verify-published-b"
            );
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);
            var publishedEntryB = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                publishedSettingsB,
                targetManifest,
                PrepareCommand,
                "verify-published-b"
            );
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                entryA,
                publishedEntryB,
                PrepareCommand,
                "verify-published-b"
            );
            var verifiedB = await ValidateLiveSafeAsync(
                reader,
                publishedSettingsB,
                targetManifest,
                PrepareCommand,
                "verify-published-b",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                publishedSettingsB,
                publishedEntryB,
                verifiedB,
                targetManifest,
                PrepareCommand,
                "verify-published-b"
            );
            VerifyProvisionedMatchesPublished(provisioned, publishedEntryB, verifiedB);
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsureTargetFileUnchanged(
                paths.TargetSettingsPathB,
                publishedBSha,
                "verify-published-b"
            );
            EnsureActiveFileUnchanged(paths.ActiveSettingsPathA, aSha);
            EnsureBackupConsistentDuringPrepare(paths.BackupSettingsPathR, backupRShaAtStart, aSha);
            ActualResultGetRecovery.Clear(paths.RecoveryStatePath);

            return new ActualResultGetPrepareResult(
                provisioned.DatabaseName,
                provisioned.Generation,
                provisioned.ReaderRoleName,
                provisioned.SchemaSha256,
                provisioned.FixtureSha256,
                ReusedExisting: false
            );
        }
    }

    private static void EnsureActiveFileUnchanged(string activeSettingsPathA, string expectedSha)
    {
        if (!File.Exists(activeSettingsPathA))
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );
        }

        var currentSha = ActualResultGetGuard.ComputeBytesSha256(
            File.ReadAllBytes(activeSettingsPathA)
        );
        if (!string.Equals(currentSha, expectedSha, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );
        }
    }

    private static void EnsureTargetFileUnchanged(
        string targetSettingsPathB,
        string expectedSha,
        string stage
    )
    {
        if (!File.Exists(targetSettingsPathB))
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                stage,
                "TargetSettingsChangedDuringPrepare"
            );
        }

        var currentSha = ActualResultGetGuard.ComputeBytesSha256(
            File.ReadAllBytes(targetSettingsPathB)
        );
        if (!string.Equals(currentSha, expectedSha, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                stage,
                "TargetSettingsChangedDuringPrepare"
            );
        }
    }

    private static void EnsureBackupConsistentDuringPrepare(
        string backupSettingsPathR,
        string? backupRShaAtStart,
        string activeShaA
    )
    {
        if (backupRShaAtStart is not null)
        {
            if (!File.Exists(backupSettingsPathR))
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "check-r",
                    "ConflictingBackupFile"
                );
            }

            var currentRSha = ActualResultGetGuard.ComputeBytesSha256(
                File.ReadAllBytes(backupSettingsPathR)
            );
            if (!string.Equals(currentRSha, backupRShaAtStart, StringComparison.Ordinal))
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "check-r",
                    "ConflictingBackupFile"
                );
            }

            return;
        }

        if (File.Exists(backupSettingsPathR))
        {
            var currentRSha = ActualResultGetGuard.ComputeBytesSha256(
                File.ReadAllBytes(backupSettingsPathR)
            );
            if (!string.Equals(currentRSha, activeShaA, StringComparison.Ordinal))
            {
                throw new ActualResultGetOperationException(
                    PrepareCommand,
                    "check-r",
                    "ConflictingBackupFile"
                );
            }
        }
    }

    private static void VerifyProvisionedMatchesPublished(
        ReadDatabaseIdentity provisioned,
        ReadDatabaseRegistryEntry publishedEntry,
        ReadDatabaseIdentity verifiedLive
    )
    {
        if (
            !string.Equals(
                provisioned.Generation,
                publishedEntry.Generation,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.DatabaseName,
                publishedEntry.DatabaseName,
                StringComparison.Ordinal
            )
            || provisioned.DatabaseOid != publishedEntry.DatabaseOid
            || !string.Equals(
                provisioned.ReaderRoleName,
                publishedEntry.ReaderRoleName,
                StringComparison.Ordinal
            )
            || provisioned.ReaderRoleOid != publishedEntry.ReaderRoleOid
            || !string.Equals(
                provisioned.ServerIdentity,
                publishedEntry.ServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.OwnershipNonce,
                publishedEntry.OwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.SchemaSha256,
                publishedEntry.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                provisioned.FixtureSha256,
                publishedEntry.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                provisioned.Generation,
                verifiedLive.Generation,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.DatabaseName,
                verifiedLive.DatabaseName,
                StringComparison.Ordinal
            )
            || provisioned.DatabaseOid != verifiedLive.DatabaseOid
            || !string.Equals(
                provisioned.ReaderRoleName,
                verifiedLive.ReaderRoleName,
                StringComparison.Ordinal
            )
            || provisioned.ReaderRoleOid != verifiedLive.ReaderRoleOid
            || !string.Equals(
                provisioned.ServerIdentity,
                verifiedLive.ServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.OwnershipNonce,
                verifiedLive.OwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                provisioned.SchemaSha256,
                verifiedLive.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                provisioned.FixtureSha256,
                verifiedLive.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ActualResultGetOperationException(
                PrepareCommand,
                "verify-published-b",
                "ProvisionedIdentityMismatch"
            );
        }
    }

    private static async Task<ActualResultGetPrepareResult> DefaultExecutePrepareAsync(
        string requestedEnvFile,
        CancellationToken cancellationToken
    )
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(
            ActualResultGetPaths.FindRepositoryRoot()
        );
        var reader = new ActualResultGetReader();
        var seed = new ActualResultGetSeed();

        return await ExecutePrepareAsync(
            paths,
            requestedEnvFile,
            reader,
            seed,
            async (adminSettings, manifest, targetPathB, registryDir, expectedServerId, ct) =>
            {
                var provisioner = new ReadTestDatabaseProvisioner(
                    adminSettings,
                    manifest,
                    targetPathB,
                    registryDir,
                    fixtureProfileId: ActualResultGetSnapshot.TargetProfileId,
                    seedAction: (context, adminConn, token) =>
                        seed.SeedAllAsync(context, adminConn, token),
                    expectedServerIdentity: expectedServerId,
                    skipBroadRecovery: true,
                    acquireLifecycleLock: false,
                    onReadyBeforePublish: readyEntry =>
                    {
                        ActualResultGetRecovery.Save(
                            paths.RecoveryStatePath,
                            new ActualResultGetRecoveryState(
                                PrepareCommand,
                                ActualResultGetRecovery.PhasePrepareReadyUnpublished,
                                null,
                                null,
                                null,
                                null,
                                readyEntry.Generation,
                                DateTimeOffset.UtcNow
                            )
                        );
                    }
                );

                return await provisioner.PrepareAsync(refresh: true, ct);
            },
            cancellationToken: cancellationToken
        );
    }

    private static async Task<ReadDatabaseIdentity> ValidateLiveSafeAsync(
        IActualResultGetReader reader,
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
        string operation,
        string stage,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await reader.ValidateAsync(settings, expectedManifest, cancellationToken);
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
    }

    private static IEnumerable<string> GetLocalAssemblyMigrations()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=metadata_only;Username=metadata_only")
            .Options;
        using var context = new BrewBotDbContext(options);
        return context.Database.GetMigrations().ToArray();
    }

    private static bool TryParsePrepareArgs(string[] args, out string? envFile)
    {
        envFile = null;
        if (args is null || args.Length != 3)
        {
            return false;
        }

        if (
            !string.Equals(args[0], PrepareCommand, StringComparison.Ordinal)
            || !string.Equals(args[1], "--env-file", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(args[2])
            || args[2].StartsWith("--", StringComparison.Ordinal)
        )
        {
            return false;
        }

        envFile = args[2];
        return true;
    }

    private static bool TryParseSelectArgs(string[] args, out string? action)
    {
        action = null;
        if (args is null || args.Length != 2)
        {
            return false;
        }

        if (!string.Equals(args[0], SelectCommand, StringComparison.Ordinal))
        {
            return false;
        }

        if (
            string.Equals(args[1], ActivateSubcommand, StringComparison.Ordinal)
            || string.Equals(args[1], RollbackSubcommand, StringComparison.Ordinal)
        )
        {
            action = args[1];
            return true;
        }

        return false;
    }
}
