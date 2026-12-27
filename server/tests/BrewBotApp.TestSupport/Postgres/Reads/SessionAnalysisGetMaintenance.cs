using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record SessionAnalysisProvisionRequest(
    TestDatabaseSettings AdminSettings,
    ReadDatabaseManifest ExpectedManifest,
    string TargetSettingsPathB,
    string RegistryDirectory,
    string FixtureProfileId,
    string ExpectedServerIdentity,
    bool SkipBroadRecovery,
    bool AcquireLifecycleLock,
    bool Refresh,
    Action<ReadDatabaseRegistryEntry> OnReadyBeforePublish
);

public sealed record SessionAnalysisGetPrepareResult(
    string DatabaseName,
    string Generation,
    string ReaderRoleName,
    string SchemaSha256,
    string FixtureSha256,
    bool ReusedExisting
);

public static class SessionAnalysisGetMaintenance
{
    public static async Task<SessionAnalysisGetPrepareResult> PrepareAsync(
        SessionAnalysisGetPaths paths,
        string requestedEnvFile,
        IActualResultGetReader reader,
        SessionAnalysisGetSeed seed,
        Func<
            SessionAnalysisProvisionRequest,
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
        cancellationToken.ThrowIfCancellationRequested();

        paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
        paths.ValidateAdminEnvPath(requestedEnvFile, validateGitIgnoredAndUntracked);
        SessionAnalysisGetGuard.ValidateNoConflictingEnvironmentOverrides(
            paths.ActiveSettingsPathA,
            getEnvVar
        );

        TestDatabaseSettings adminSettings;
        try
        {
            // Explicitly load ONLY the root ignored .env file — never environment overrides.
            adminSettings = TestDatabaseSettings.FromSources(null, null, paths.AdminEnvFilePath);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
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
                SessionAnalysisGetCommands.PrepareCommand,
                "lock",
                "LockContention",
                null,
                ex
            );
        }

        await using (lifecycleLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);

            var predecessorManifest = SessionAnalysisGetGuard.LoadAndVerifyPredecessorManifest();
            var targetManifest = SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();
            var migrationsProvider = getAssemblyMigrations ?? GetLocalAssemblyMigrations;
            try
            {
                seed.VerifyAssemblyMigrations(migrationsProvider());
            }
            catch (Exception ex)
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
                    "verify-migrations",
                    "MigrationMismatch",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            SessionAnalysisGetGuard.EnsureNoPendingPredecessorRecovery(paths);
            SessionAnalysisGetGuard.EnsureNoOwnRecoveryState(paths);
            ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
                paths.RegistryDirectory,
                SessionAnalysisGetCommands.PrepareCommand,
                "preflight-registry"
            );
            paths.EnsureNoUnexpectedFilesInTargetDirectory();

            // Validate active A (actual-results-v1) — read-only preflight, never modify A.
            if (!File.Exists(paths.ActiveSettingsPathA))
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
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
                SessionAnalysisGetCommands.PrepareCommand,
                "validate-a"
            );
            ActualResultGetGuard.VerifyEffectiveReaderMatchesExplicit(
                paths.ActiveSettingsPathA,
                settingsA,
                loadEffectiveReader
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );
            var entryA = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                settingsA,
                predecessorManifest,
                SessionAnalysisGetGuard.PredecessorProfileId,
                SessionAnalysisGetCommands.PrepareCommand,
                "validate-a"
            );
            var liveA = await ValidateLiveSafeAsync(
                reader,
                settingsA,
                predecessorManifest,
                "validate-a",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                settingsA,
                entryA,
                liveA,
                predecessorManifest,
                SessionAnalysisGetCommands.PrepareCommand,
                "validate-a"
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );

            // Idempotent reuse of an existing completely valid B (session-analysis-v1) — no reprovision.
            if (File.Exists(paths.TargetSettingsPathB))
            {
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                paths.EnsureNoUnexpectedFilesInTargetDirectory();
                var existingBBytes = await File.ReadAllBytesAsync(
                    paths.TargetSettingsPathB,
                    cancellationToken
                );
                var existingBSha = ActualResultGetGuard.ComputeBytesSha256(existingBBytes);
                var settingsB = ActualResultGetGuard.LoadExplicitSettings(
                    paths.TargetSettingsPathB,
                    SessionAnalysisGetCommands.PrepareCommand,
                    "validate-existing-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                SessionAnalysisGetGuard.EnsureFileUnchanged(
                    paths.TargetSettingsPathB,
                    existingBSha,
                    "validate-existing-b",
                    "TargetSettingsChangedDuringPrepare"
                );
                SessionAnalysisGetGuard.EnsureFileUnchanged(
                    paths.ActiveSettingsPathA,
                    aSha,
                    "verify-a-immutable",
                    "ActiveSettingsChangedDuringPrepare"
                );
                var entryB = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                    paths.RegistryDirectory,
                    settingsB,
                    targetManifest,
                    SessionAnalysisGetGuard.TargetProfileId,
                    SessionAnalysisGetCommands.PrepareCommand,
                    "validate-existing-b"
                );
                SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                    paths.RegistryDirectory,
                    targetManifest,
                    entryB.Generation
                );
                ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                    entryA,
                    entryB,
                    SessionAnalysisGetCommands.PrepareCommand,
                    "validate-existing-b"
                );
                var liveB = await ValidateLiveSafeAsync(
                    reader,
                    settingsB,
                    targetManifest,
                    "validate-existing-b",
                    cancellationToken
                );
                ActualResultGetGuard.ValidateLiveIdentityMatches(
                    settingsB,
                    entryB,
                    liveB,
                    targetManifest,
                    SessionAnalysisGetCommands.PrepareCommand,
                    "validate-existing-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                SessionAnalysisGetGuard.EnsureFileUnchanged(
                    paths.TargetSettingsPathB,
                    existingBSha,
                    "validate-existing-b",
                    "TargetSettingsChangedDuringPrepare"
                );
                SessionAnalysisGetGuard.EnsureFileUnchanged(
                    paths.ActiveSettingsPathA,
                    aSha,
                    "verify-a-immutable",
                    "ActiveSettingsChangedDuringPrepare"
                );

                return new SessionAnalysisGetPrepareResult(
                    liveB.DatabaseName,
                    liveB.Generation,
                    liveB.ReaderRoleName,
                    liveB.SchemaSha256,
                    liveB.FixtureSha256,
                    ReusedExisting: true
                );
            }

            // Refuse duplicate DB creation if a Ready session-analysis-v1 generation already exists without B.
            SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                paths.RegistryDirectory,
                targetManifest
            );
            bool hasUnreconciledCentral;
            try
            {
                hasUnreconciledCentral = ReadDatabaseRegistry.HasUnreconciledCentralChanges(
                    paths.RegistryDirectory
                );
            }
            catch (Exception ex)
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
                    "preflight-registry",
                    "RegistryLoadFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            if (hasUnreconciledCentral)
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
                    "preflight-registry",
                    "UnreconciledRegistryHistory"
                );
            }
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );

            var request = new SessionAnalysisProvisionRequest(
                adminSettings,
                targetManifest,
                paths.TargetSettingsPathB,
                paths.RegistryDirectory,
                SessionAnalysisGetGuard.TargetProfileId,
                entryA.ServerIdentity,
                SkipBroadRecovery: true,
                AcquireLifecycleLock: false,
                Refresh: true,
                OnReadyBeforePublish: readyEntry =>
                {
                    ActualResultGetRecovery.Save(
                        paths.RecoveryStatePath,
                        new ActualResultGetRecoveryState(
                            SessionAnalysisGetCommands.PrepareCommand,
                            ActualResultGetRecovery.PhasePrepareReadyUnpublished,
                            null,
                            null,
                            null,
                            entryA.Generation,
                            readyEntry.Generation,
                            DateTimeOffset.UtcNow
                        )
                    );
                }
            );

            ReadDatabaseIdentity provisioned;
            try
            {
                provisioned = await provisionNewGeneration(request, cancellationToken);
            }
            catch (ActualResultGetOperationException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
                    "provision",
                    "ProvisionFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            // Retain evidence & marker on any verification failure — never drop or clean up automatically.
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            paths.EnsureNoUnexpectedFilesInTargetDirectory();
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );

            if (!File.Exists(paths.TargetSettingsPathB))
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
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
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-published-b"
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.TargetSettingsPathB,
                publishedBSha,
                "verify-published-b",
                "TargetSettingsChangedDuringPrepare"
            );
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );
            var publishedEntryB = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                publishedSettingsB,
                targetManifest,
                SessionAnalysisGetGuard.TargetProfileId,
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-published-b"
            );
            SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                paths.RegistryDirectory,
                targetManifest,
                publishedEntryB.Generation
            );
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                entryA,
                publishedEntryB,
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-published-b"
            );
            var verifiedB = await ValidateLiveSafeAsync(
                reader,
                publishedSettingsB,
                targetManifest,
                "verify-published-b",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                publishedSettingsB,
                publishedEntryB,
                verifiedB,
                targetManifest,
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-published-b"
            );
            SessionAnalysisGetGuard.VerifyProvisionedMatchesPublished(
                provisioned,
                publishedEntryB,
                verifiedB
            );

            // Revalidate active A (SELECT-only) on success to prove A stayed healthy and untouched.
            var revalidatedA = await ValidateLiveSafeAsync(
                reader,
                settingsA,
                predecessorManifest,
                "revalidate-a",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                settingsA,
                entryA,
                revalidatedA,
                predecessorManifest,
                SessionAnalysisGetCommands.PrepareCommand,
                "revalidate-a"
            );

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.TargetSettingsPathB,
                publishedBSha,
                "verify-published-b",
                "TargetSettingsChangedDuringPrepare"
            );
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );

            ActualResultGetRecovery.Clear(paths.RecoveryStatePath);

            return new SessionAnalysisGetPrepareResult(
                provisioned.DatabaseName,
                provisioned.Generation,
                provisioned.ReaderRoleName,
                provisioned.SchemaSha256,
                provisioned.FixtureSha256,
                ReusedExisting: false
            );
        }
    }

    private static async Task<ReadDatabaseIdentity> ValidateLiveSafeAsync(
        IActualResultGetReader reader,
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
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
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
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
}
