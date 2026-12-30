using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ReadDatabaseRegistryEntry(
    string Generation,
    string DatabaseName,
    uint DatabaseOid,
    string ReaderRoleName,
    uint ReaderRoleOid,
    string ServerIdentity,
    string OwnershipNonce,
    string Stage,
    string SchemaSha256,
    string FixtureSha256,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CleanedUpAtUtc = null
);

public static class ReadDatabaseRegistry
{
    private static readonly Regex generationRegex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);
    private static readonly Regex nonceRegex = new("^[0-9a-f]{48}$", RegexOptions.Compiled);
    private static readonly HashSet<string> validStages = new(StringComparer.Ordinal)
    {
        "IntentSaved",
        "RoleCommitted",
        "DatabaseCreated",
        "Migrated",
        "Seeded",
        "AclConfigured",
        "Ready",
        "Failed",
        "CleanedUp",
    };
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly JsonSerializerOptions strictCentralJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private static readonly object memoryLock = new();

    public static string DefaultRegistryDirectory =>
        Path.Combine(Directory.GetCurrentDirectory(), ".artifacts", "persistent-get-databases");

    public static IReadOnlyList<ReadDatabaseRegistryEntry> LoadEntries(string registryDirectory) =>
        LoadEntriesCore(registryDirectory, out _, out _, disallowUnmappedCentralMembers: false);

    internal static IReadOnlyList<ReadDatabaseRegistryEntry> LoadEntriesWithPhysical(
        string registryDirectory,
        out IReadOnlyList<ReadDatabaseRegistryEntry> physicalEntries
    ) =>
        LoadEntriesCore(
            registryDirectory,
            out _,
            out physicalEntries,
            disallowUnmappedCentralMembers: false
        );

    internal static bool HasUnreconciledCentralChanges(string registryDirectory)
    {
        LoadEntriesCore(
            registryDirectory,
            out var wouldModifyCentral,
            out _,
            disallowUnmappedCentralMembers: true
        );
        return wouldModifyCentral;
    }

    private static IReadOnlyList<ReadDatabaseRegistryEntry> LoadEntriesCore(
        string registryDirectory,
        out bool wouldModifyCentral,
        out IReadOnlyList<ReadDatabaseRegistryEntry> physicalEntries,
        bool disallowUnmappedCentralMembers
    )
    {
        lock (memoryLock)
        {
            var registryFilePath = Path.Combine(registryDirectory, "registry.json");
            var json = File.Exists(registryFilePath) ? File.ReadAllText(registryFilePath) : "[]";

            try
            {
                var hasUnmappedCentralMembers = false;
                List<ReadDatabaseRegistryEntry>? entries;
                if (disallowUnmappedCentralMembers)
                {
                    try
                    {
                        entries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
                            json,
                            strictCentralJsonOptions
                        );
                    }
                    catch (JsonException)
                    {
                        entries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
                            json,
                            jsonOptions
                        );
                        hasUnmappedCentralMembers = true;
                    }
                }
                else
                {
                    entries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
                        json,
                        jsonOptions
                    );
                }
                if (entries is null)
                {
                    throw new InvalidOperationException("Registry root must be a non-null array.");
                }
                var physical = new List<ReadDatabaseRegistryEntry>(entries.Count);
                var merged = new Dictionary<string, ReadDatabaseRegistryEntry>(
                    StringComparer.Ordinal
                );
                foreach (var entry in entries)
                {
                    ValidateEntry(entry);
                    physical.Add(entry);
                    if (!merged.TryAdd(entry.Generation, entry))
                    {
                        throw new InvalidOperationException(
                            "Registry contains duplicate generations."
                        );
                    }
                }
                var central = new Dictionary<string, ReadDatabaseRegistryEntry>(
                    merged,
                    StringComparer.Ordinal
                );
                foreach (
                    var journalPath in Directory.Exists(registryDirectory)
                        ? Directory.EnumerateFiles(registryDirectory, "*.stage.json")
                        : []
                )
                {
                    var journal =
                        JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                            File.ReadAllText(journalPath),
                            jsonOptions
                        ) ?? throw new InvalidOperationException("Generation journal is null.");
                    ValidateEntry(journal);
                    if (
                        !string.Equals(
                            Path.GetFileName(journalPath),
                            $"{journal.Generation}.stage.json",
                            StringComparison.Ordinal
                        )
                    )
                    {
                        throw new InvalidOperationException(
                            "Generation journal filename does not match its identity."
                        );
                    }
                    physical.Add(journal);
                    if (!merged.TryGetValue(journal.Generation, out var existingCentral))
                    {
                        merged[journal.Generation] = journal;
                    }
                    else
                    {
                        EnsureSameIdentity(existingCentral, journal);
                        merged[journal.Generation] = Reconcile(existingCentral, journal);
                    }
                }
                physicalEntries = physical;
                wouldModifyCentral =
                    hasUnmappedCentralMembers
                    || merged.Count != central.Count
                    || merged.Any(pair =>
                        !central.TryGetValue(pair.Key, out var centralEntry)
                        || pair.Value != centralEntry
                    );
                return merged.Values.OrderBy(e => e.CreatedAtUtc).ToList();
            }
            catch (Exception ex)
            {
                // Fail-closed on corrupted registry to prevent silent overwriting of ownership history
                throw new InvalidOperationException(
                    $"Registry file '{registryFilePath}' is corrupted or malformed. Failing closed.",
                    ex
                );
            }
        }
    }

    private static void ValidateEntry(ReadDatabaseRegistryEntry entry)
    {
        if (
            entry is null
            || string.IsNullOrEmpty(entry.Generation)
            || !generationRegex.IsMatch(entry.Generation)
            || !string.Equals(
                entry.DatabaseName,
                $"bbget_{entry.Generation}",
                StringComparison.Ordinal
            )
            || !string.Equals(
                entry.ReaderRoleName,
                $"bbgetr_{entry.Generation}",
                StringComparison.Ordinal
            )
            || Encoding.UTF8.GetByteCount(entry.DatabaseName) > 63
            || Encoding.UTF8.GetByteCount(entry.ReaderRoleName) > 63
            || string.IsNullOrEmpty(entry.OwnershipNonce)
            || !nonceRegex.IsMatch(entry.OwnershipNonce)
            || string.IsNullOrWhiteSpace(entry.ServerIdentity)
            || !validStages.Contains(entry.Stage)
            || entry.CreatedAtUtc == default
            || entry.SchemaSha256 is null
            || !Regex.IsMatch(entry.SchemaSha256, "^[0-9a-f]{64}$")
            || entry.FixtureSha256 is null
            || !Regex.IsMatch(entry.FixtureSha256, "^[0-9a-f]{64}$")
            || (
                entry.Stage
                    is "DatabaseCreated"
                        or "Migrated"
                        or "Seeded"
                        or "AclConfigured"
                        or "Ready"
                && entry.DatabaseOid == 0
            )
            || (
                entry.Stage
                    is "RoleCommitted"
                        or "DatabaseCreated"
                        or "Migrated"
                        or "Seeded"
                        or "AclConfigured"
                        or "Ready"
                && entry.ReaderRoleOid == 0
            )
        )
        {
            throw new InvalidOperationException(
                "Persistent GET registry contains an incomplete or inconsistent ownership record."
            );
        }
    }

    public static void SaveEntry(string registryDirectory, ReadDatabaseRegistryEntry entry) =>
        SaveEntry(registryDirectory, entry, beforeStageWrite: null, beforeCentralReplace: null);

    internal static void SaveEntry(
        string registryDirectory,
        ReadDatabaseRegistryEntry entry,
        Action<ReadDatabaseRegistryEntry>? beforeStageWrite,
        Action<ReadDatabaseRegistryEntry>? beforeCentralReplace
    )
    {
        ValidateEntry(entry);
        lock (memoryLock)
        {
            Directory.CreateDirectory(registryDirectory);

            // Validate the full durable history before changing either journal or central registry.
            var entries = LoadEntries(registryDirectory).ToList();
            var existingIndex = entries.FindIndex(e =>
                string.Equals(e.Generation, entry.Generation, StringComparison.Ordinal)
            );
            if (existingIndex >= 0)
            {
                EnsureSameIdentity(entries[existingIndex], entry);
                EnsureTransition(entries[existingIndex], entry);
            }

            // 1. Save per-generation journal file atomically
            beforeStageWrite?.Invoke(entry);
            var stageFilePath = Path.Combine(registryDirectory, $"{entry.Generation}.stage.json");
            var tempStagePath = $"{stageFilePath}.{Guid.NewGuid():N}.tmp";
            var stageJson = JsonSerializer.Serialize(entry, jsonOptions);
            File.WriteAllText(tempStagePath, stageJson);
            try
            {
                if (File.Exists(stageFilePath))
                {
                    File.Replace(tempStagePath, stageFilePath, null);
                }
                else
                {
                    File.Move(tempStagePath, stageFilePath);
                }
            }
            catch
            {
                if (File.Exists(tempStagePath))
                {
                    File.Delete(tempStagePath);
                }
                throw;
            }

            // 2. Update central registry
            var registryFilePath = Path.Combine(registryDirectory, "registry.json");
            if (existingIndex >= 0)
            {
                entries[existingIndex] = entry;
            }
            else
            {
                entries.Add(entry);
            }

            beforeCentralReplace?.Invoke(entry);
            var tempRegistryPath = $"{registryFilePath}.{Guid.NewGuid():N}.tmp";
            var updatedJson = JsonSerializer.Serialize(entries, jsonOptions);
            File.WriteAllText(tempRegistryPath, updatedJson);
            try
            {
                if (File.Exists(registryFilePath))
                {
                    File.Replace(tempRegistryPath, registryFilePath, null);
                }
                else
                {
                    File.Move(tempRegistryPath, registryFilePath);
                }
            }
            catch
            {
                if (File.Exists(tempRegistryPath))
                {
                    File.Delete(tempRegistryPath);
                }
                throw;
            }
        }
    }

    internal static bool HasSameImmutableIdentity(
        ReadDatabaseRegistryEntry first,
        ReadDatabaseRegistryEntry second
    ) =>
        first.Generation == second.Generation
        && first.DatabaseName == second.DatabaseName
        && first.ReaderRoleName == second.ReaderRoleName
        && first.ServerIdentity == second.ServerIdentity
        && first.OwnershipNonce == second.OwnershipNonce
        && first.SchemaSha256 == second.SchemaSha256
        && first.FixtureSha256 == second.FixtureSha256
        && first.CreatedAtUtc == second.CreatedAtUtc
        && (
            first.DatabaseOid == 0
            || second.DatabaseOid == 0
            || first.DatabaseOid == second.DatabaseOid
        )
        && (
            first.ReaderRoleOid == 0
            || second.ReaderRoleOid == 0
            || first.ReaderRoleOid == second.ReaderRoleOid
        );

    private static void EnsureSameIdentity(
        ReadDatabaseRegistryEntry first,
        ReadDatabaseRegistryEntry second
    )
    {
        if (!HasSameImmutableIdentity(first, second))
        {
            throw new InvalidOperationException(
                "Persistent GET registry histories contain conflicting immutable generation identity."
            );
        }
    }

    private static ReadDatabaseRegistryEntry Reconcile(
        ReadDatabaseRegistryEntry central,
        ReadDatabaseRegistryEntry journal
    )
    {
        EnsureSameIdentity(central, journal);
        if (central.Stage == journal.Stage)
        {
            return central with
            {
                DatabaseOid = central.DatabaseOid == 0 ? journal.DatabaseOid : central.DatabaseOid,
                ReaderRoleOid =
                    central.ReaderRoleOid == 0 ? journal.ReaderRoleOid : central.ReaderRoleOid,
            };
        }

        if (CanTransition(central.Stage, journal.Stage))
        {
            return journal with
            {
                DatabaseOid = central.DatabaseOid == 0 ? journal.DatabaseOid : central.DatabaseOid,
                ReaderRoleOid =
                    central.ReaderRoleOid == 0 ? journal.ReaderRoleOid : central.ReaderRoleOid,
            };
        }

        if (CanTransition(journal.Stage, central.Stage))
        {
            return central with
            {
                DatabaseOid = central.DatabaseOid == 0 ? journal.DatabaseOid : central.DatabaseOid,
                ReaderRoleOid =
                    central.ReaderRoleOid == 0 ? journal.ReaderRoleOid : central.ReaderRoleOid,
            };
        }

        throw new InvalidOperationException(
            "Persistent GET registry histories contain conflicting stage transitions."
        );
    }

    private static void EnsureTransition(
        ReadDatabaseRegistryEntry previous,
        ReadDatabaseRegistryEntry next
    )
    {
        EnsureSameIdentity(previous, next);
        if (
            !CanTransition(previous.Stage, next.Stage)
            || (previous.DatabaseOid != 0 && next.DatabaseOid == 0)
            || (previous.ReaderRoleOid != 0 && next.ReaderRoleOid == 0)
        )
        {
            throw new InvalidOperationException(
                $"Persistent GET registry stage cannot transition from '{previous.Stage}' to '{next.Stage}'."
            );
        }
    }

    private static bool CanTransition(string from, string to)
    {
        if (from == to)
        {
            return true;
        }
        if (from is "Ready" or "CleanedUp")
        {
            return false;
        }
        if (from == "Failed")
        {
            return to == "CleanedUp";
        }
        if (to is "Failed" or "CleanedUp")
        {
            return true;
        }

        return Array.IndexOf(stageOrder, to) > Array.IndexOf(stageOrder, from);
    }

    private static readonly string[] stageOrder =
    [
        "IntentSaved",
        "RoleCommitted",
        "DatabaseCreated",
        "Migrated",
        "Seeded",
        "AclConfigured",
        "Ready",
    ];

    public static ReadDatabaseRegistryEntry? GetLatestReady(string registryDirectory)
    {
        var entries = LoadEntries(registryDirectory);
        return entries
            .Where(e => string.Equals(e.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.CreatedAtUtc)
            .FirstOrDefault();
    }

    public static ReadDatabaseRegistryEntry? FindEntry(string registryDirectory, string generation)
    {
        var entries = LoadEntries(registryDirectory);
        return entries.FirstOrDefault(e =>
            string.Equals(e.Generation, generation, StringComparison.OrdinalIgnoreCase)
        );
    }
}
