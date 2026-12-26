using System.Security.Cryptography;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class ActualResultGetGuard
{
    private static readonly string[] forbiddenOverrideVariables =
    [
        "BREWBOT_TEST_READ_CONNECTION",
        "BREWBOT_TEST_READ_GENERATION",
        "BREWBOT_TEST_READ_FIXTURE_PROFILE",
    ];

    private static readonly string[] envFileVariables =
    [
        "BREWBOT_TEST_READ_ENV_FILE",
        "BREWBOT_TEST_GET_ENV_FILE",
    ];

    public static void ValidateNoConflictingEnvironmentOverrides(
        string expectedActiveSettingsPathA,
        Func<string, EnvironmentVariableTarget, string?>? getEnvVar = null
    )
    {
        var reader = getEnvVar ?? Environment.GetEnvironmentVariable;
        var expectedFull = Path.GetFullPath(expectedActiveSettingsPathA);

        foreach (
            var target in new[]
            {
                EnvironmentVariableTarget.Process,
                EnvironmentVariableTarget.User,
            }
        )
        {
            foreach (var variable in forbiddenOverrideVariables)
            {
                var value = reader(variable, target);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    throw new ActualResultGetOperationException(
                        "actual-results-get",
                        "environment",
                        "ConflictingEnvironmentOverride"
                    );
                }
            }

            foreach (var variable in envFileVariables)
            {
                var value = reader(variable, target);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    var resolved = Path.GetFullPath(value.Trim());
                    if (!string.Equals(resolved, expectedFull, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ActualResultGetOperationException(
                            "actual-results-get",
                            "environment",
                            "ConflictingEnvironmentOverride"
                        );
                    }
                }
            }
        }
    }

    public static ReadTestDatabaseSettings LoadExplicitSettings(
        string settingsPath,
        string operation,
        string stage
    )
    {
        if (string.IsNullOrWhiteSpace(settingsPath) || !File.Exists(settingsPath))
        {
            throw new ActualResultGetOperationException(operation, stage, "SettingsFileMissing");
        }

        try
        {
            return ReadTestDatabaseSettings.FromSources(null, null, settingsPath);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "InvalidSettingsFile",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }
    }

    public static void VerifyEffectiveReaderMatchesExplicit(
        string activeSettingsPathA,
        ReadTestDatabaseSettings explicitSettings,
        Func<string, ReadTestDatabaseSettings>? loadEffectiveReader = null
    )
    {
        var loader = loadEffectiveReader ?? ReadTestDatabaseSettings.Load;
        ReadTestDatabaseSettings effective;
        try
        {
            effective = loader(activeSettingsPathA);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "effective-reader",
                "EffectiveReaderLoadFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        if (
            !string.Equals(
                effective.ReadConnectionString,
                explicitSettings.ReadConnectionString,
                StringComparison.Ordinal
            )
            || !string.Equals(
                effective.Generation,
                explicitSettings.Generation,
                StringComparison.Ordinal
            )
            || !string.Equals(
                effective.DatabaseName,
                explicitSettings.DatabaseName,
                StringComparison.Ordinal
            )
            || !string.Equals(
                effective.ReaderRoleName,
                explicitSettings.ReaderRoleName,
                StringComparison.Ordinal
            )
            || effective.ExpectedDatabaseOid != explicitSettings.ExpectedDatabaseOid
            || effective.ExpectedReaderRoleOid != explicitSettings.ExpectedReaderRoleOid
            || !string.Equals(
                effective.ExpectedServerIdentity,
                explicitSettings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                effective.ExpectedOwnershipNonce,
                explicitSettings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                effective.FixtureProfileId,
                explicitSettings.FixtureProfileId,
                StringComparison.Ordinal
            )
        )
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "effective-reader",
                "EffectiveReaderMismatch"
            );
        }
    }

    public static ReadDatabaseRegistryEntry RequireMatchingReadyRegistryEntry(
        string registryDirectory,
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
        string operation,
        string stage
    )
    {
        var expectedProfileId =
            expectedManifest.Tables.Count == ActualResultGetSnapshot.TargetTableCount
                ? ActualResultGetSnapshot.TargetProfileId
                : ActualResultGetSnapshot.PredecessorProfileId;

        return RequireMatchingReadyRegistryEntry(
            registryDirectory,
            settings,
            expectedManifest,
            expectedProfileId,
            operation,
            stage
        );
    }

    public static ReadDatabaseRegistryEntry RequireMatchingReadyRegistryEntry(
        string registryDirectory,
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
        string expectedProfileId,
        string operation,
        string stage
    )
    {
        if (!string.Equals(settings.FixtureProfileId, expectedProfileId, StringComparison.Ordinal))
        {
            throw new ActualResultGetOperationException(operation, stage, "ProfileMismatch");
        }

        ReadDatabaseRegistryEntry? entry;
        try
        {
            entry = ReadDatabaseRegistry.FindEntry(registryDirectory, settings.Generation);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "RegistryLoadFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        if (entry is null)
        {
            throw new ActualResultGetOperationException(operation, stage, "RegistryEntryMissing");
        }

        if (
            !string.Equals(entry.Stage, "Ready", StringComparison.Ordinal)
            || entry.CleanedUpAtUtc is not null
        )
        {
            throw new ActualResultGetOperationException(operation, stage, "RegistryEntryNotReady");
        }

        if (
            !settings.ExpectedDatabaseOid.HasValue
            || !settings.ExpectedReaderRoleOid.HasValue
            || !string.Equals(entry.Generation, settings.Generation, StringComparison.Ordinal)
            || !string.Equals(entry.DatabaseName, settings.DatabaseName, StringComparison.Ordinal)
            || !string.Equals(
                entry.ReaderRoleName,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
            || entry.DatabaseOid != settings.ExpectedDatabaseOid.Value
            || entry.ReaderRoleOid != settings.ExpectedReaderRoleOid.Value
            || !string.Equals(
                entry.ServerIdentity,
                settings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                entry.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                entry.SchemaSha256,
                expectedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                entry.FixtureSha256,
                expectedManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "RegistryIdentityMismatch"
            );
        }

        return entry;
    }

    public static void ValidateLiveIdentityMatches(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry entry,
        ReadDatabaseIdentity liveIdentity,
        ReadDatabaseManifest expectedManifest,
        string operation,
        string stage
    )
    {
        if (
            !string.Equals(liveIdentity.Generation, settings.Generation, StringComparison.Ordinal)
            || !string.Equals(
                liveIdentity.DatabaseName,
                settings.DatabaseName,
                StringComparison.Ordinal
            )
            || !string.Equals(
                liveIdentity.ReaderRoleName,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
            || liveIdentity.DatabaseOid != entry.DatabaseOid
            || liveIdentity.ReaderRoleOid != entry.ReaderRoleOid
            || !string.Equals(
                liveIdentity.ServerIdentity,
                entry.ServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                liveIdentity.OwnershipNonce,
                entry.OwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                liveIdentity.SchemaSha256,
                expectedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                liveIdentity.FixtureSha256,
                expectedManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ActualResultGetOperationException(operation, stage, "LiveIdentityMismatch");
        }
    }

    public static void ValidateDistinctGenerationsSameServer(
        ReadDatabaseRegistryEntry oldEntry,
        ReadDatabaseRegistryEntry newEntry,
        string operation,
        string stage
    )
    {
        if (
            !string.Equals(
                oldEntry.ServerIdentity,
                newEntry.ServerIdentity,
                StringComparison.Ordinal
            )
        )
        {
            throw new ActualResultGetOperationException(operation, stage, "ServerIdentityMismatch");
        }

        if (
            string.Equals(oldEntry.Generation, newEntry.Generation, StringComparison.Ordinal)
            || string.Equals(
                oldEntry.DatabaseName,
                newEntry.DatabaseName,
                StringComparison.OrdinalIgnoreCase
            )
            || oldEntry.DatabaseOid == newEntry.DatabaseOid
            || string.Equals(
                oldEntry.ReaderRoleName,
                newEntry.ReaderRoleName,
                StringComparison.OrdinalIgnoreCase
            )
            || oldEntry.ReaderRoleOid == newEntry.ReaderRoleOid
            || string.Equals(
                oldEntry.OwnershipNonce,
                newEntry.OwnershipNonce,
                StringComparison.Ordinal
            )
        )
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "GenerationIdentityCollision"
            );
        }
    }

    public static void EnsureNoUnfinishedRegistryStages(
        string registryDirectory,
        string operation,
        string stage
    )
    {
        IReadOnlyList<ReadDatabaseRegistryEntry> entries;
        try
        {
            entries = ReadDatabaseRegistry.LoadEntries(registryDirectory);
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "RegistryLoadFailed",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }

        var hasUnfinished = entries.Any(entry =>
            !string.Equals(entry.Stage, "Ready", StringComparison.Ordinal)
            && !string.Equals(entry.Stage, "CleanedUp", StringComparison.Ordinal)
            && !string.Equals(entry.Stage, "Failed", StringComparison.Ordinal)
        );

        if (hasUnfinished)
        {
            throw new ActualResultGetOperationException(
                operation,
                stage,
                "UnfinishedRegistryStage"
            );
        }
    }

    public static string ComputeBytesSha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
