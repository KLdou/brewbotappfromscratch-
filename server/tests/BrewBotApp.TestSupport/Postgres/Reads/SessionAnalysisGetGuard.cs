namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class SessionAnalysisGetGuard
{
    public const string PredecessorProfileId = ReadFixtureProfiles.ActualResultsId;
    public const string PredecessorSchemaSha256 = ActualResultGetSnapshot.TargetSchemaSha256;
    public const string PredecessorFixtureSha256 = ActualResultGetSnapshot.TargetFixtureSha256;
    public const int PredecessorTableCount = ActualResultGetSnapshot.TargetTableCount;

    public const string TargetProfileId = ReadFixtureProfiles.SessionAnalysisId;
    public const string TargetSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";
    public const string TargetFixtureSha256 =
        "755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c";
    public const int TargetTableCount = 36;
    public const string EmptyLedgerSha256 =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    public static readonly IReadOnlyList<string> TargetMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public static ReadDatabaseManifest LoadAndVerifyPredecessorManifest() =>
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest();

    public static ReadDatabaseManifest LoadAndVerifyTargetManifest()
    {
        ReadDatabaseManifest manifest;
        ReadDatabaseManifest generated;
        try
        {
            manifest = ReadFixtureProfiles.Resolve(TargetProfileId).LoadExpectedManifest();
            generated = ReadFixtureProfiles.GenerateExpectedManifest(TargetProfileId);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-target-manifest",
                "ManifestDrift",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        if (!manifest.Matches(generated, out _))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-target-manifest",
                "ManifestDrift"
            );
        }

        var ledger = manifest.Tables.SingleOrDefault(t =>
            string.Equals(t.TableName, "usage_ledger_allocation", StringComparison.Ordinal)
        );

        if (
            !string.Equals(
                manifest.SchemaSha256,
                TargetSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                manifest.FixtureSha256,
                TargetFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || manifest.Tables.Count != TargetTableCount
            || !manifest.Migrations.SequenceEqual(TargetMigrations, StringComparer.Ordinal)
            || ledger is null
            || ledger.RowCount != 0
            || !string.Equals(
                ledger.ContentSha256,
                EmptyLedgerSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-target-manifest",
                "PinnedManifestMismatch"
            );
        }

        return manifest;
    }

    public static void ValidateNoConflictingEnvironmentOverrides(
        string expectedActiveSettingsPathA,
        Func<string, EnvironmentVariableTarget, string?>? getEnvVar = null
    )
    {
        try
        {
            ActualResultGetGuard.ValidateNoConflictingEnvironmentOverrides(
                expectedActiveSettingsPathA,
                getEnvVar
            );
        }
        catch (ActualResultGetOperationException ex)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                ex.Stage,
                ex.FailureKind,
                ex.SqlState,
                ex
            );
        }
    }

    public static void EnsureNoPendingPredecessorRecovery(SessionAnalysisGetPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (File.Exists(paths.PredecessorRecoveryStatePath))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "predecessor-recovery",
                "PendingPredecessorRecovery"
            );
        }
    }

    public static void EnsureNoOwnRecoveryState(SessionAnalysisGetPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (File.Exists(paths.RecoveryStatePath))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "recovery",
                "UnresolvedRecoveryState"
            );
        }
    }

    public static void EnsureNoExistingReadyTargetWithoutSettings(
        string registryDirectory,
        ReadDatabaseManifest targetManifest,
        string? linkedGeneration = null
    )
    {
        ArgumentNullException.ThrowIfNull(targetManifest);
        IReadOnlyList<ReadDatabaseRegistryEntry> entries;
        IReadOnlyList<ReadDatabaseRegistryEntry> physicalEntries;
        try
        {
            entries = ReadDatabaseRegistry.LoadEntriesWithPhysical(
                registryDirectory,
                out physicalEntries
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

        var matchingPhysicalTargets = physicalEntries
            .Where(entry =>
                string.Equals(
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

        var hasInconsistentCleanupState = matchingPhysicalTargets.Any(entry =>
            (
                string.Equals(entry.Stage, "Ready", StringComparison.Ordinal)
                && entry.CleanedUpAtUtc is not null
            )
            || (
                (
                    string.Equals(entry.Stage, "Failed", StringComparison.Ordinal)
                    || string.Equals(entry.Stage, "CleanedUp", StringComparison.Ordinal)
                ) && entry.CleanedUpAtUtc is null
            )
        );

        if (hasInconsistentCleanupState)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "preflight-registry",
                "InconsistentTargetRegistryEntry"
            );
        }

        var matchingTargets = entries
            .Where(entry =>
                string.Equals(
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

        var existingReady = matchingTargets.Any(entry =>
            string.Equals(entry.Stage, "Ready", StringComparison.Ordinal)
            && entry.CleanedUpAtUtc is null
            && !string.Equals(entry.Generation, linkedGeneration, StringComparison.Ordinal)
        );

        if (existingReady)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "preflight-registry",
                "ExistingReadyTargetWithoutSettings"
            );
        }
    }

    public static void VerifyProvisionedMatchesPublished(
        ReadDatabaseIdentity provisioned,
        ReadDatabaseRegistryEntry publishedEntry,
        ReadDatabaseIdentity verifiedLive
    )
    {
        ArgumentNullException.ThrowIfNull(provisioned);
        ArgumentNullException.ThrowIfNull(publishedEntry);
        ArgumentNullException.ThrowIfNull(verifiedLive);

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
                SessionAnalysisGetCommands.PrepareCommand,
                "verify-published-b",
                "ProvisionedIdentityMismatch"
            );
        }
    }

    public static void EnsureFileUnchanged(
        string filePath,
        string expectedSha256,
        string stage,
        string failureKind
    )
    {
        if (!File.Exists(filePath))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                stage,
                failureKind
            );
        }

        var currentSha = ActualResultGetGuard.ComputeBytesSha256(File.ReadAllBytes(filePath));
        if (!string.Equals(currentSha, expectedSha256, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                stage,
                failureKind
            );
        }
    }
}
