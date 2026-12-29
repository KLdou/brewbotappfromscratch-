using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentResourcesProvisionRequest(
    TestDatabaseSettings AdminSettings,
    ReadDatabaseManifest ExpectedManifest,
    string TargetSettingsPathC,
    string RegistryDirectory,
    string FixtureProfileId,
    string ExpectedServerIdentity,
    bool SkipBroadRecovery,
    bool AcquireLifecycleLock,
    bool Refresh,
    Action<ReadDatabaseRegistryEntry> OnReadyBeforePublish
);

public sealed record EquipmentResourcesGetPrepareResult(
    string DatabaseName,
    string Generation,
    string ReaderRoleName,
    string SchemaSha256,
    string FixtureSha256,
    bool ReusedExisting
);

public static class EquipmentResourcesGetMaintenance
{
    public static async Task<EquipmentResourcesGetPrepareResult> PrepareAsync(
        EquipmentResourcesGetPaths paths,
        string requestedEnvFile,
        IActualResultGetReader reader,
        EquipmentResourcesGetSeed seed,
        Func<
            EquipmentResourcesProvisionRequest,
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
        EquipmentResourcesGetGuard.ValidateNoConflictingEnvironmentOverrides(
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
                EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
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

            var predecessorManifestA =
                EquipmentResourcesGetGuard.LoadAndVerifyPredecessorManifestA();
            var predecessorManifestB =
                EquipmentResourcesGetGuard.LoadAndVerifyPredecessorManifestB();
            var targetManifest = EquipmentResourcesGetGuard.LoadAndVerifyTargetManifest();
            var migrationsProvider = getAssemblyMigrations ?? GetLocalAssemblyMigrations;
            try
            {
                seed.VerifyAssemblyMigrations(migrationsProvider());
            }
            catch (Exception ex)
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "verify-migrations",
                    "MigrationMismatch",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            EquipmentResourcesGetGuard.EnsureNoPendingPredecessorRecovery(paths);
            EquipmentResourcesGetGuard.EnsureNoOwnRecoveryState(paths);
            ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
                paths.RegistryDirectory,
                EquipmentResourcesGetCommands.PrepareCommand,
                "preflight-registry"
            );
            paths.EnsureNoUnexpectedFilesInTargetDirectory();

            // Validate active A (actual-results-v1) — read-only preflight, never modify A.
            if (!File.Exists(paths.ActiveSettingsPathA))
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                "validate-a"
            );
            ActualResultGetGuard.VerifyEffectiveReaderMatchesExplicit(
                paths.ActiveSettingsPathA,
                settingsA,
                loadEffectiveReader
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EquipmentResourcesGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );
            var entryA = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                settingsA,
                predecessorManifestA,
                EquipmentResourcesGetGuard.PredecessorProfileIdA,
                EquipmentResourcesGetCommands.PrepareCommand,
                "validate-a"
            );
            var liveA = await ValidateLiveSafeAsync(
                reader,
                settingsA,
                predecessorManifestA,
                "validate-a",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                settingsA,
                entryA,
                liveA,
                predecessorManifestA,
                EquipmentResourcesGetCommands.PrepareCommand,
                "validate-a"
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EquipmentResourcesGetGuard.EnsureFileUnchanged(
                paths.ActiveSettingsPathA,
                aSha,
                "verify-a-immutable",
                "ActiveSettingsChangedDuringPrepare"
            );

            // Validate predecessor B (session-analysis-v1) if present — read-only preflight, never modify B.
            string? bSha = null;
            ReadTestDatabaseSettings? settingsB = null;
            ReadDatabaseRegistryEntry? entryB = null;
            if (File.Exists(paths.PredecessorSettingsPathB))
            {
                var bBytesBefore = await File.ReadAllBytesAsync(
                    paths.PredecessorSettingsPathB,
                    cancellationToken
                );
                bSha = ActualResultGetGuard.ComputeBytesSha256(bBytesBefore);
                settingsB = ActualResultGetGuard.LoadExplicitSettings(
                    paths.PredecessorSettingsPathB,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EnsurePredecessorsUnchanged(paths, aSha, bSha);
                entryB = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                    paths.RegistryDirectory,
                    settingsB,
                    predecessorManifestB,
                    EquipmentResourcesGetGuard.PredecessorProfileIdB,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-b"
                );
                ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                    entryA,
                    entryB,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-b"
                );
                var liveB = await ValidateLiveSafeAsync(
                    reader,
                    settingsB,
                    predecessorManifestB,
                    "validate-b",
                    cancellationToken
                );
                ActualResultGetGuard.ValidateLiveIdentityMatches(
                    settingsB,
                    entryB,
                    liveB,
                    predecessorManifestB,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-b"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EnsurePredecessorsUnchanged(paths, aSha, bSha);
            }

            // Idempotent reuse of an existing completely valid C (equipment-resources-v1) — no reprovision.
            if (File.Exists(paths.TargetSettingsPathC))
            {
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                paths.EnsureNoUnexpectedFilesInTargetDirectory();
                var existingCBytes = await File.ReadAllBytesAsync(
                    paths.TargetSettingsPathC,
                    cancellationToken
                );
                var existingCSha = ActualResultGetGuard.ComputeBytesSha256(existingCBytes);
                var settingsC = ActualResultGetGuard.LoadExplicitSettings(
                    paths.TargetSettingsPathC,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-existing-c"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EquipmentResourcesGetGuard.EnsureFileUnchanged(
                    paths.TargetSettingsPathC,
                    existingCSha,
                    "validate-existing-c",
                    "TargetSettingsChangedDuringPrepare"
                );
                EnsurePredecessorsUnchanged(paths, aSha, bSha);
                var entryC = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                    paths.RegistryDirectory,
                    settingsC,
                    targetManifest,
                    EquipmentResourcesGetGuard.TargetProfileId,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-existing-c"
                );
                EquipmentResourcesGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                    paths.RegistryDirectory,
                    targetManifest,
                    entryC.Generation
                );
                ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                    entryA,
                    entryC,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-existing-c"
                );
                if (entryB is not null)
                {
                    ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                        entryB,
                        entryC,
                        EquipmentResourcesGetCommands.PrepareCommand,
                        "validate-existing-c"
                    );
                }

                var liveC = await ValidateLiveSafeAsync(
                    reader,
                    settingsC,
                    targetManifest,
                    "validate-existing-c",
                    cancellationToken
                );
                ActualResultGetGuard.ValidateLiveIdentityMatches(
                    settingsC,
                    entryC,
                    liveC,
                    targetManifest,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "validate-existing-c"
                );
                paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
                EquipmentResourcesGetGuard.EnsureFileUnchanged(
                    paths.TargetSettingsPathC,
                    existingCSha,
                    "validate-existing-c",
                    "TargetSettingsChangedDuringPrepare"
                );
                EnsurePredecessorsUnchanged(paths, aSha, bSha);

                return new EquipmentResourcesGetPrepareResult(
                    liveC.DatabaseName,
                    liveC.Generation,
                    liveC.ReaderRoleName,
                    liveC.SchemaSha256,
                    liveC.FixtureSha256,
                    ReusedExisting: true
                );
            }

            // Refuse duplicate DB creation if a Ready equipment-resources-v1 generation already exists without C.
            EquipmentResourcesGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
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
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "preflight-registry",
                    "RegistryLoadFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            if (hasUnreconciledCentral)
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "preflight-registry",
                    "UnreconciledRegistryHistory"
                );
            }

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EnsurePredecessorsUnchanged(paths, aSha, bSha);

            var request = new EquipmentResourcesProvisionRequest(
                adminSettings,
                targetManifest,
                paths.TargetSettingsPathC,
                paths.RegistryDirectory,
                EquipmentResourcesGetGuard.TargetProfileId,
                entryA.ServerIdentity,
                SkipBroadRecovery: true,
                AcquireLifecycleLock: false,
                Refresh: true,
                OnReadyBeforePublish: readyEntry =>
                {
                    ActualResultGetRecovery.Save(
                        paths.RecoveryStatePath,
                        new ActualResultGetRecoveryState(
                            EquipmentResourcesGetCommands.PrepareCommand,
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
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "provision",
                    "ProvisionFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex),
                    ex
                );
            }

            // Retain evidence & marker on any verification failure — never drop or clean up automatically.
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            paths.EnsureNoUnexpectedFilesInTargetDirectory();
            EnsurePredecessorsUnchanged(paths, aSha, bSha);

            if (!File.Exists(paths.TargetSettingsPathC))
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "verify-published-c",
                    "SettingsFileMissing"
                );
            }

            var publishedCBytes = await File.ReadAllBytesAsync(
                paths.TargetSettingsPathC,
                cancellationToken
            );
            var publishedCSha = ActualResultGetGuard.ComputeBytesSha256(publishedCBytes);
            var publishedSettingsC = ActualResultGetGuard.LoadExplicitSettings(
                paths.TargetSettingsPathC,
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-published-c"
            );
            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EquipmentResourcesGetGuard.EnsureFileUnchanged(
                paths.TargetSettingsPathC,
                publishedCSha,
                "verify-published-c",
                "TargetSettingsChangedDuringPrepare"
            );
            EnsurePredecessorsUnchanged(paths, aSha, bSha);
            var publishedEntryC = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                publishedSettingsC,
                targetManifest,
                EquipmentResourcesGetGuard.TargetProfileId,
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-published-c"
            );
            EquipmentResourcesGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                paths.RegistryDirectory,
                targetManifest,
                publishedEntryC.Generation
            );
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                entryA,
                publishedEntryC,
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-published-c"
            );
            if (entryB is not null)
            {
                ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                    entryB,
                    publishedEntryC,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "verify-published-c"
                );
            }

            var verifiedC = await ValidateLiveSafeAsync(
                reader,
                publishedSettingsC,
                targetManifest,
                "verify-published-c",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                publishedSettingsC,
                publishedEntryC,
                verifiedC,
                targetManifest,
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-published-c"
            );
            EquipmentResourcesGetGuard.VerifyProvisionedMatchesPublished(
                provisioned,
                publishedEntryC,
                verifiedC
            );

            // Revalidate active A (SELECT-only) on success to prove A stayed healthy and untouched.
            var revalidatedA = await ValidateLiveSafeAsync(
                reader,
                settingsA,
                predecessorManifestA,
                "revalidate-a",
                cancellationToken
            );
            ActualResultGetGuard.ValidateLiveIdentityMatches(
                settingsA,
                entryA,
                revalidatedA,
                predecessorManifestA,
                EquipmentResourcesGetCommands.PrepareCommand,
                "revalidate-a"
            );

            if (settingsB is not null && entryB is not null)
            {
                var revalidatedB = await ValidateLiveSafeAsync(
                    reader,
                    settingsB,
                    predecessorManifestB,
                    "revalidate-b",
                    cancellationToken
                );
                ActualResultGetGuard.ValidateLiveIdentityMatches(
                    settingsB,
                    entryB,
                    revalidatedB,
                    predecessorManifestB,
                    EquipmentResourcesGetCommands.PrepareCommand,
                    "revalidate-b"
                );
            }

            paths.ValidateAll(requireAdminEnvExists: true, validateGitIgnoredAndUntracked);
            EquipmentResourcesGetGuard.EnsureFileUnchanged(
                paths.TargetSettingsPathC,
                publishedCSha,
                "verify-published-c",
                "TargetSettingsChangedDuringPrepare"
            );
            EnsurePredecessorsUnchanged(paths, aSha, bSha);

            ActualResultGetRecovery.Clear(paths.RecoveryStatePath);

            return new EquipmentResourcesGetPrepareResult(
                provisioned.DatabaseName,
                provisioned.Generation,
                provisioned.ReaderRoleName,
                provisioned.SchemaSha256,
                provisioned.FixtureSha256,
                ReusedExisting: false
            );
        }
    }

    private static void EnsurePredecessorsUnchanged(
        EquipmentResourcesGetPaths paths,
        string aSha,
        string? bSha
    )
    {
        EquipmentResourcesGetGuard.EnsureFileUnchanged(
            paths.ActiveSettingsPathA,
            aSha,
            "verify-a-immutable",
            "ActiveSettingsChangedDuringPrepare"
        );
        if (bSha is not null)
        {
            EquipmentResourcesGetGuard.EnsureFileUnchanged(
                paths.PredecessorSettingsPathB,
                bSha,
                "verify-b-immutable",
                "PredecessorSettingsChangedDuringPrepare"
            );
        }
        else
        {
            EquipmentResourcesGetGuard.EnsureFileStillAbsent(
                paths.PredecessorSettingsPathB,
                "verify-b-immutable",
                "PredecessorSettingsChangedDuringPrepare"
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
                EquipmentResourcesGetCommands.PrepareCommand,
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
