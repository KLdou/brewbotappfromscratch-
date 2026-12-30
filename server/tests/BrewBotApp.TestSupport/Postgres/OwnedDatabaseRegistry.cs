using System.Text.Json;

namespace BrewBotApp.TestSupport.Postgres;

public static class OwnedDatabaseStages
{
    public const string IntentSaved = "IntentSaved";
    public const string RoleCommitted = "RoleCommitted";
    public const string DatabaseCreated = "DatabaseCreated";
    public const string DatabaseMarked = "DatabaseMarked";
    public const string OwnerTransferred = "OwnerTransferred";
    public const string RuntimeGranted = "RuntimeGranted";
    public const string RuntimeEnabled = "RuntimeEnabled";
    public const string Ready = "Ready";
}

public sealed record OwnedDatabaseRecord(
    string RunnerRunId,
    string LeaseId,
    string DatabaseName,
    string RoleName,
    long? DatabaseOid,
    long? RoleOid,
    string Nonce,
    string ServerIdentity,
    int OwnerProcessId,
    long OwnerProcessStartUtcTicks,
    int RunnerProcessId,
    long RunnerProcessStartUtcTicks,
    DateTimeOffset CreatedAtUtc,
    string Stage
);

public sealed record OwnedDatabaseRegistryEntry(
    string SourcePath,
    OwnedDatabaseRecord? Record,
    string? ErrorCode
);

public static class OwnedDatabaseRegistry
{
    private static readonly JsonSerializerOptions jsonOptions = new() { WriteIndented = true };

    public static string RegistryDirectory { get; } = GetRegistryDirectory();

    public static string GetRecordPath(
        string runnerRunId,
        string leaseId,
        string? directory = null
    ) => Path.Combine(directory ?? RegistryDirectory, $"{runnerRunId}-{leaseId}.json");

    public static string GetLockPath(string leaseId, string? directory = null) =>
        Path.Combine(directory ?? RegistryDirectory, $"{leaseId}.lock");

    public static FileStream AcquireExclusiveLock(string leaseId, string? directory = null)
    {
        var targetDirectory = directory ?? RegistryDirectory;
        Directory.CreateDirectory(targetDirectory);
        return new FileStream(
            GetLockPath(leaseId, targetDirectory),
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None
        );
    }

    public static void ReleaseExclusiveLock(
        FileStream stream,
        string leaseId,
        string? directory = null
    )
    {
        stream.Dispose();
        try
        {
            File.Delete(GetLockPath(leaseId, directory));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Save(OwnedDatabaseRecord record, string? directory = null)
    {
        var registryDirectory = directory ?? RegistryDirectory;
        Directory.CreateDirectory(registryDirectory);
        var path = GetRecordPath(record.RunnerRunId, record.LeaseId, registryDirectory);
        var uniqueId = Guid.NewGuid().ToString("N");
        var tempPath = path + $".{uniqueId}.tmp";
        var backupPath = path + $".{uniqueId}.bak";
        try
        {
            using (
                var stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.WriteThrough
                )
            )
            {
                JsonSerializer.Serialize(stream, record, jsonOptions);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, backupPath);
            }
            else
            {
                File.Move(tempPath, path, overwrite: false);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }
        }
    }

    public static IReadOnlyList<OwnedDatabaseRegistryEntry> ReadEntries(string? directory = null) =>
        ReadEntries(directory, onStreamOpened: null);

    internal static IReadOnlyList<OwnedDatabaseRegistryEntry> ReadEntries(
        string? directory,
        Action<string>? onStreamOpened,
        Action<string>? beforeOpen = null,
        Func<string, FileStream>? openStream = null,
        Func<string, string[]>? enumerateFiles = null
    )
    {
        var registryDirectory = directory ?? RegistryDirectory;
        if (!Directory.Exists(registryDirectory))
        {
            return [];
        }

        var enumerator =
            enumerateFiles
            ?? (dir => Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly));
        var opener =
            openStream
            ?? (
                filePath => new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read | FileShare.Delete
                )
            );

        string[] paths;
        try
        {
            paths = enumerator(registryDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return
            [
                new OwnedDatabaseRegistryEntry(
                    registryDirectory,
                    null,
                    "RegistryDirectoryUnreadable"
                ),
            ];
        }

        var entries = new List<OwnedDatabaseRegistryEntry>(paths.Length);
        foreach (var path in paths)
        {
            try
            {
                beforeOpen?.Invoke(path);
                using var stream = opener(path);
                onStreamOpened?.Invoke(path);
                var record = JsonSerializer.Deserialize<OwnedDatabaseRecord>(stream);
                entries.Add(
                    record is null
                        ? new OwnedDatabaseRegistryEntry(path, null, "RegistryJsonNull")
                        : new OwnedDatabaseRegistryEntry(path, record, null)
                );
            }
            catch (JsonException)
            {
                entries.Add(new OwnedDatabaseRegistryEntry(path, null, "RegistryInvalidJson"));
            }
            catch (FileNotFoundException)
            {
                if (!IsPathConfirmedRemoved(registryDirectory, path, enumerator))
                {
                    entries.Add(
                        new OwnedDatabaseRegistryEntry(path, null, "RegistryEntryUnreadable")
                    );
                }
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
                entries.Add(new OwnedDatabaseRegistryEntry(path, null, "RegistryEntryUnreadable"));
            }
        }

        return entries;
    }

    private static bool IsPathConfirmedRemoved(
        string registryDirectory,
        string missingPath,
        Func<string, string[]> enumerateFiles
    )
    {
        try
        {
            var currentPaths = enumerateFiles(registryDirectory);
            var fullMissingPath = Path.GetFullPath(missingPath);
            var comparer = OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal;
            return !currentPaths.Any(candidate =>
                comparer.Equals(Path.GetFullPath(candidate), fullMissingPath)
            );
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static IReadOnlyList<OwnedDatabaseRecord> LoadAll() => LoadAll(directory: null);

    internal static IReadOnlyList<OwnedDatabaseRecord> LoadAll(
        string? directory,
        Action<string>? onStreamOpened = null,
        Action<string>? beforeOpen = null,
        Func<string, FileStream>? openStream = null,
        Func<string, string[]>? enumerateFiles = null
    )
    {
        var entries = ReadEntries(
            directory,
            onStreamOpened,
            beforeOpen,
            openStream,
            enumerateFiles
        );
        if (entries.Any(entry => entry.ErrorCode is not null))
        {
            throw new InvalidOperationException(
                "The owned PostgreSQL registry contains unreadable evidence."
            );
        }

        return entries.Select(entry => entry.Record!).ToArray();
    }

    public static void Delete(OwnedDatabaseRecord record, string? directory = null)
    {
        var path = GetRecordPath(record.RunnerRunId, record.LeaseId, directory);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static string GetRegistryDirectory()
    {
        var configured = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_OWNERSHIP_DIR",
            EnvironmentVariableTarget.Process
        );
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        var current = new DirectoryInfo(Environment.CurrentDirectory);
        while (current is not null)
        {
            if (
                Directory.Exists(Path.Combine(current.FullName, "scripts"))
                && Directory.Exists(Path.Combine(current.FullName, "server"))
            )
            {
                return Path.Combine(current.FullName, ".artifacts", "owned-test-databases");
            }
            current = current.Parent;
        }

        throw new InvalidOperationException(
            "The project-local owned PostgreSQL registry directory could not be located."
        );
    }
}
