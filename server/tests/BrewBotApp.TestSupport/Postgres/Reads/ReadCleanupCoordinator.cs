namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ReadCleanupOutcome(bool Completed, string DatabaseResult, string RoleResult);

public sealed record ReadOwnedResourceIdentity(bool Exists, uint Oid, string? Marker);

public sealed record ReadOwnedResourceDecision(bool IsAbsent, bool IsOwned);

public static class ReadCleanupCoordinator
{
    public static ReadOwnedResourceDecision EvaluateIdentity(
        ReadOwnedResourceIdentity live,
        uint expectedOid,
        string expectedMarker
    ) =>
        new(
            !live.Exists,
            live.Exists
                && expectedOid != 0
                && live.Oid == expectedOid
                && string.Equals(live.Marker, expectedMarker, StringComparison.Ordinal)
        );

    public static Task<ReadCleanupOutcome> HandleProvisioningFailureAsync(
        ReadDatabaseRegistryEntry entry,
        Func<Task<ReadCleanupOutcome>> cleanup
    )
    {
        if (string.Equals(entry.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(
                new ReadCleanupOutcome(
                    false,
                    "database: retained because generation is Ready",
                    "role: retained because generation is Ready"
                )
            );
        }

        return cleanup();
    }

    public static async Task<ReadCleanupOutcome> ExecuteAsync(
        Func<CancellationToken, Task<string>> cleanupDatabase,
        Func<CancellationToken, Task<string>> cleanupRole
    )
    {
        var databaseResult = await ExecuteOneAsync("database", cleanupDatabase);
        var roleResult = await ExecuteOneAsync("role", cleanupRole);
        var completed = IsComplete(databaseResult, "database") && IsComplete(roleResult, "role");
        return new ReadCleanupOutcome(completed, databaseResult, roleResult);
    }

    private static async Task<string> ExecuteOneAsync(
        string resource,
        Func<CancellationToken, Task<string>> cleanup
    )
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            return await cleanup(timeout.Token);
        }
        catch (Exception exception)
        {
            return $"{resource}: cleanup failed ({exception.GetType().Name})";
        }
    }

    private static bool IsComplete(string result, string resource) =>
        result.StartsWith($"{resource}: absent", StringComparison.Ordinal)
        || result.StartsWith($"{resource}: dropped", StringComparison.Ordinal);
}
