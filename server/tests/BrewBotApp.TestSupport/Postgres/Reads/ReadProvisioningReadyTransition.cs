namespace BrewBotApp.TestSupport.Postgres.Reads;

internal static class ReadProvisioningReadyTransition
{
    public static async Task<ReadDatabaseRegistryEntry> CommitReadyAndPublishAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry currentRecord,
        Action<ReadDatabaseRegistryEntry>? onReadyBeforePublish,
        Func<Task> publishSettingsAsync,
        Func<Task<ReadCleanupOutcome>> cleanup,
        Action<string, ReadDatabaseRegistryEntry>? saveEntry = null
    )
    {
        ArgumentNullException.ThrowIfNull(currentRecord);
        ArgumentNullException.ThrowIfNull(publishSettingsAsync);
        ArgumentNullException.ThrowIfNull(cleanup);

        var save = saveEntry ?? ReadDatabaseRegistry.SaveEntry;
        var committedRecord = currentRecord;
        try
        {
            var readyCandidate = currentRecord with { Stage = "Ready" };

            // Record recovery marker BEFORE marking Ready so interruption before publish cannot lose linkage.
            // Do NOT promote committedRecord until durable SaveEntry(Ready) succeeds.
            onReadyBeforePublish?.Invoke(readyCandidate);
            save(registryDirectory, readyCandidate);
            committedRecord = readyCandidate;

            await publishSettingsAsync();
            return committedRecord;
        }
        catch (Exception provisioningError)
        {
            await HandleProvisioningFailureAsync(
                registryDirectory,
                committedRecord,
                provisioningError,
                cleanup,
                save
            );
            throw;
        }
    }

    public static async Task HandleProvisioningFailureAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry expectedRecord,
        Exception provisioningError,
        Func<Task<ReadCleanupOutcome>> cleanup,
        Action<string, ReadDatabaseRegistryEntry>? saveEntry = null
    )
    {
        ArgumentNullException.ThrowIfNull(expectedRecord);
        ArgumentNullException.ThrowIfNull(provisioningError);
        ArgumentNullException.ThrowIfNull(cleanup);

        var save = saveEntry ?? ReadDatabaseRegistry.SaveEntry;
        var knownReady = string.Equals(
            expectedRecord.Stage,
            "Ready",
            StringComparison.OrdinalIgnoreCase
        );

        ReadDatabaseRegistryEntry? durableEntry;
        Exception? inspectionError = null;
        try
        {
            durableEntry = ReadDatabaseRegistry.FindEntry(
                registryDirectory,
                expectedRecord.Generation
            );
        }
        catch (Exception ex)
        {
            durableEntry = null;
            inspectionError = ex;
        }

        if (knownReady)
        {
            // Once SaveEntry(Ready) succeeded, NEVER clean up or rewrite to Failed even if the
            // registry subsequently appears stale, missing, corrupt, or foreign.
            _ = await ReadCleanupCoordinator.HandleProvisioningFailureAsync(
                expectedRecord,
                cleanup
            );
            if (
                inspectionError is null
                && durableEntry is not null
                && ReadDatabaseRegistry.HasSameImmutableIdentity(expectedRecord, durableEntry)
                && string.Equals(durableEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
            )
            {
                return;
            }

            if (inspectionError is not null)
            {
                throw new AggregateException(
                    "Provisioning failed after Ready was committed, and durable registry state could not be confirmed as Ready; retaining Ready generation without cleanup or Failed rewrite.",
                    provisioningError,
                    new InvalidOperationException(
                        $"Durable registry inspection failed ({inspectionError.GetType().Name}).",
                        inspectionError
                    )
                );
            }

            throw new AggregateException(
                "Provisioning failed after Ready was committed, and durable registry state no longer confirms Ready for this generation; retaining Ready generation without cleanup or Failed rewrite.",
                provisioningError
            );
        }

        if (inspectionError is not null)
        {
            throw new AggregateException(
                "Provisioning failed and durable registry state could not be verified (corrupt or inconsistent); failing closed without cleanup or Failed rewrite.",
                provisioningError,
                new InvalidOperationException(
                    $"Durable registry inspection failed ({inspectionError.GetType().Name}).",
                    inspectionError
                )
            );
        }

        if (durableEntry is null)
        {
            throw new AggregateException(
                "Provisioning failed and durable registry entry for this generation is missing; failing closed without cleanup or Failed rewrite.",
                provisioningError
            );
        }

        if (!ReadDatabaseRegistry.HasSameImmutableIdentity(expectedRecord, durableEntry))
        {
            throw new AggregateException(
                "Provisioning failed and durable registry entry identity does not match this generation; failing closed without cleanup or Failed rewrite.",
                provisioningError
            );
        }

        if (string.Equals(durableEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
        {
            // Retain any generation that is durably Ready (including journal-only Ready ahead of central).
            _ = await ReadCleanupCoordinator.HandleProvisioningFailureAsync(durableEntry, cleanup);
            return;
        }

        if (!IsInFlightNonReadyStage(durableEntry.Stage))
        {
            throw new AggregateException(
                "Provisioning failed and durable registry stage is unexpected for an active provisioning attempt; failing closed without cleanup or Failed rewrite.",
                provisioningError
            );
        }

        ReadCleanupOutcome cleanupOutcome;
        try
        {
            cleanupOutcome = await ReadCleanupCoordinator.HandleProvisioningFailureAsync(
                durableEntry,
                cleanup
            );
        }
        catch (Exception cleanupError)
        {
            throw new ReadProvisioningCleanupException(provisioningError, cleanupError);
        }
        if (!cleanupOutcome.Completed)
        {
            throw new AggregateException(
                "Provisioning failed and ownership-verified cleanup retained at least one ambiguous resource: "
                    + cleanupOutcome.DatabaseResult
                    + "; "
                    + cleanupOutcome.RoleResult,
                provisioningError
            );
        }

        var failedEntry = durableEntry with
        {
            DatabaseOid =
                durableEntry.DatabaseOid != 0
                    ? durableEntry.DatabaseOid
                    : expectedRecord.DatabaseOid,
            ReaderRoleOid =
                durableEntry.ReaderRoleOid != 0
                    ? durableEntry.ReaderRoleOid
                    : expectedRecord.ReaderRoleOid,
            Stage = "Failed",
            CleanedUpAtUtc = DateTimeOffset.UtcNow,
        };

        try
        {
            save(registryDirectory, failedEntry);
        }
        catch (Exception saveFailedError)
        {
            throw new AggregateException(
                "Provisioning failed and ownership-verified cleanup completed, but persisting Failed stage in the durable registry failed.",
                provisioningError,
                new InvalidOperationException(
                    $"Durable Failed stage persistence failed ({saveFailedError.GetType().Name}).",
                    saveFailedError
                )
            );
        }
    }

    private static bool IsInFlightNonReadyStage(string stage) =>
        stage
            is "IntentSaved"
                or "RoleCommitted"
                or "DatabaseCreated"
                or "Migrated"
                or "Seeded"
                or "AclConfigured";
}
