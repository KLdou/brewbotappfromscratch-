namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class EquipmentResourcesGetGuard
{
    public const string PredecessorProfileIdA = ReadFixtureProfiles.ActualResultsId;
    public const string PredecessorProfileIdB = ReadFixtureProfiles.SessionAnalysisId;

    public const string TargetProfileId = ReadFixtureProfiles.EquipmentResourcesId;
    public const string TargetSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";
    public const string TargetFixtureSha256 =
        "cbcbad9374a03ed0c619a0712adfaa5d6fd91714bba90a4c2b1b96da0a5e8506";
    public const int TargetTableCount = 39;
    public const string EmptyLedgerSha256 = SessionAnalysisGetGuard.EmptyLedgerSha256;

    public static readonly IReadOnlyList<string> TargetMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public static ReadDatabaseManifest LoadAndVerifyPredecessorManifestA() =>
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest();

    public static ReadDatabaseManifest LoadAndVerifyPredecessorManifestB() =>
        SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();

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
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-target-manifest",
                "ManifestDrift",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        if (!manifest.Matches(generated, out _))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                ex.Stage,
                ex.FailureKind,
                ex.SqlState,
                ex
            );
        }
    }

    public static void EnsureNoPendingPredecessorRecovery(EquipmentResourcesGetPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (
            File.Exists(paths.PredecessorRecoveryStatePathA)
            || File.Exists(paths.PredecessorRecoveryStatePathB)
        )
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                "predecessor-recovery",
                "PendingPredecessorRecovery"
            );
        }
    }

    public static void EnsureNoOwnRecoveryState(EquipmentResourcesGetPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (File.Exists(paths.RecoveryStatePath))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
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
        try
        {
            SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                registryDirectory,
                targetManifest,
                linkedGeneration
            );
        }
        catch (ActualResultGetOperationException ex)
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                ex.Stage,
                ex.FailureKind,
                ex.SqlState,
                ex
            );
        }
    }

    public static void VerifyProvisionedMatchesPublished(
        ReadDatabaseIdentity provisioned,
        ReadDatabaseRegistryEntry publishedEntry,
        ReadDatabaseIdentity verifiedLive
    )
    {
        try
        {
            SessionAnalysisGetGuard.VerifyProvisionedMatchesPublished(
                provisioned,
                publishedEntry,
                verifiedLive
            );
        }
        catch (ActualResultGetOperationException ex)
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                "verify-published-c",
                ex.FailureKind,
                ex.SqlState,
                ex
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
        try
        {
            SessionAnalysisGetGuard.EnsureFileUnchanged(
                filePath,
                expectedSha256,
                stage,
                failureKind
            );
        }
        catch (ActualResultGetOperationException ex)
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                ex.Stage,
                ex.FailureKind,
                ex.SqlState,
                ex
            );
        }
    }

    public static void EnsureFileStillAbsent(string filePath, string stage, string failureKind)
    {
        if (File.Exists(filePath))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                stage,
                failureKind
            );
        }
    }
}
