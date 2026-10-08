using System.Diagnostics;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public sealed record CleanupFinding(string RunnerRunId, string LeaseId, string Resource, string Action, string Outcome, string ReasonCode, string? SqlState = null);
public sealed record CleanupReport(IReadOnlyList<CleanupFinding> Findings)
{
    public bool HasFailures => Findings.Any(f => f.Outcome == "failed");
}

public static class OwnedDatabaseCleanup
{
    private static readonly TimeSpan ResourceTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DatabaseDropTimeout = TimeSpan.FromSeconds(45);

    public static Task<CleanupReport> CleanupStaleAsync(TestDatabaseSettings settings, CancellationToken cancellationToken = default) => CleanupStaleAsync(settings, null, cancellationToken);

    internal static async Task<CleanupReport> CleanupStaleAsync(TestDatabaseSettings settings, string? registryDirectory, CancellationToken cancellationToken = default)
    {
        var findings = new List<CleanupFinding>();
        foreach (var entry in OwnedDatabaseRegistry.ReadEntries(registryDirectory))
        {
            var record = entry.Record;
            if (entry.ErrorCode is not null || record is null)
            {
                findings.Add(new("unknown", Path.GetFileNameWithoutExtension(entry.SourcePath), "registry", "read", "failed", entry.ErrorCode ?? "RegistryInvalid"));
                continue;
            }
            if (IsSameProcessRunning(record.OwnerProcessId, record.OwnerProcessStartUtcTicks))
            {
                findings.Add(Finding(record, "lease", "skip", "skipped", "WorkerStillActive"));
                continue;
            }
            try { findings.AddRange(await CleanupRecordAsync(settings, record, false, false, registryDirectory)); }
            catch (Exception ex) { findings.Add(Finding(record, "server", "verify", "failed", Reason(ex), SqlState(ex))); }
        }
        return new CleanupReport(findings);
    }

    internal static async Task CleanupAsync(TestDatabaseSettings settings, OwnedDatabaseRecord record, bool allowCurrentWorker, bool lockAlreadyHeld, CancellationToken cancellationToken = default)
    {
        var report = await CleanupRecordAsync(settings, record, allowCurrentWorker, lockAlreadyHeld, null);
        var failures = report.Where(f => f.Outcome == "failed").ToArray();
        if (failures.Length != 0) throw new AggregateException("Owned PostgreSQL cleanup failed.", failures.Select(f => new InvalidOperationException($"{f.Resource}:{f.ReasonCode}:{f.SqlState}")));
    }

    private static async Task<IReadOnlyList<CleanupFinding>> CleanupRecordAsync(TestDatabaseSettings settings, OwnedDatabaseRecord record, bool allowCurrentWorker, bool lockAlreadyHeld, string? registryDirectory)
    {
        var findings = new List<CleanupFinding>();
        if (!ValidIdentity(record)) return [Finding(record, "registry", "verify", "failed", "OwnershipRecordInvalid")];
        if (!allowCurrentWorker && IsSameProcessRunning(record.OwnerProcessId, record.OwnerProcessStartUtcTicks)) return [Finding(record, "lease", "skip", "skipped", "WorkerStillActive")];

        FileStream? leaseLock = null;
        try
        {
            if (!lockAlreadyHeld)
            {
                try { leaseLock = OwnedDatabaseRegistry.AcquireExclusiveLock(record.LeaseId, registryDirectory); }
                catch (IOException) { return [Finding(record, "lease", "skip", "skipped", "LeaseLocked")]; }
            }

            var builder = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString) { Timeout = 5, CommandTimeout = 5, Pooling = false };
            string server;
            try
            {
                await using var verify = new NpgsqlConnection(builder.ConnectionString);
                using var timeout = new CancellationTokenSource(ResourceTimeout);
                await verify.OpenAsync(timeout.Token).WaitAsync(ResourceTimeout);
                server = await OwnedDatabaseLease.GetServerIdentityAsync(verify, timeout.Token).WaitAsync(ResourceTimeout);
            }
            catch (Exception ex) { return [Finding(record, "server", "verify", "failed", Reason(ex), SqlState(ex))]; }
            if (!string.Equals(server, record.ServerIdentity, StringComparison.Ordinal)) return [Finding(record, "server", "verify", "failed", "ServerIdentityMismatch")];

            var roleVerified = false;
            var roleAbsent = false;
            try
            {
                using var timeout = new CancellationTokenSource(ResourceTimeout);
                await using var connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(timeout.Token).WaitAsync(ResourceTimeout);
                var role = await OwnedDatabaseLease.GetRoleOwnershipAsync(connection, record.RoleName, timeout.Token).WaitAsync(ResourceTimeout);
                if (role.Oid == 0) roleAbsent = true;
                else if (record.RoleOid.HasValue && role.Oid == record.RoleOid && role.Comment == OwnedDatabaseLease.Marker(record)) roleVerified = true;
                else findings.Add(Finding(record, "role", "verify", "failed", "OwnershipMismatch"));
            }
            catch (Exception ex) { findings.Add(Finding(record, "role", "verify", "failed", Reason(ex), SqlState(ex))); }

            var dbAbsent = false;
            var dbVerified = false;
            try
            {
                using var timeout = new CancellationTokenSource(ResourceTimeout);
                await using var connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(timeout.Token).WaitAsync(ResourceTimeout);
                var db = await FindDatabaseAsync(connection, record.DatabaseName, timeout.Token).WaitAsync(ResourceTimeout);
                if (!db.Exists) dbAbsent = true;
                else if (record.DatabaseOid.HasValue && db.Oid == record.DatabaseOid && db.Comment == OwnedDatabaseLease.Marker(record)) dbVerified = true;
                else if (!record.DatabaseOid.HasValue && record.RoleOid.HasValue && roleVerified && db.OwnerOid == record.RoleOid)
                {
                    await OwnedDatabaseLease.ExecuteAsync(connection, $"COMMENT ON DATABASE {OwnedDatabaseLease.QuoteIdentifier(record.DatabaseName)} IS '{OwnedDatabaseLease.Marker(record)}'", timeout.Token).WaitAsync(ResourceTimeout);
                    record = record with { DatabaseOid = db.Oid, Stage = OwnedDatabaseStages.DatabaseMarked };
                    OwnedDatabaseRegistry.Save(record, registryDirectory);
                    dbVerified = true;
                }
                else findings.Add(Finding(record, "database", "verify", "failed", "OwnershipMismatch"));
            }
            catch (Exception ex) { findings.Add(Finding(record, "database", "verify", "failed", Reason(ex), SqlState(ex))); }

            if (dbVerified)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(DatabaseDropTimeout);
                    await using var connection = new NpgsqlConnection(builder.ConnectionString);
                    await connection.OpenAsync(timeout.Token).WaitAsync(TimeSpan.FromSeconds(5));
                    await DropDatabaseAsync(connection, record.DatabaseName, timeout.Token).WaitAsync(DatabaseDropTimeout);
                    findings.Add(Finding(record, "database", "drop", "succeeded", "OwnedResourceRemoved"));
                    dbAbsent = true;
                }
                catch (Exception ex) { findings.Add(Finding(record, "database", "drop", "failed", Reason(ex), SqlState(ex))); }
            }
            else if (dbAbsent) findings.Add(Finding(record, "database", "drop", "succeeded", "AlreadyAbsent"));

            if (roleVerified)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(ResourceTimeout);
                    await using var connection = new NpgsqlConnection(builder.ConnectionString);
                    await connection.OpenAsync(timeout.Token).WaitAsync(ResourceTimeout);
                    await OwnedDatabaseLease.ExecuteAsync(connection, $"DROP ROLE {OwnedDatabaseLease.QuoteIdentifier(record.RoleName)}", timeout.Token).WaitAsync(ResourceTimeout);
                    findings.Add(Finding(record, "role", "drop", "succeeded", "OwnedResourceRemoved"));
                    roleAbsent = true;
                }
                catch (Exception ex) { findings.Add(Finding(record, "role", "drop", "failed", Reason(ex), SqlState(ex))); }
            }
            else if (roleAbsent) findings.Add(Finding(record, "role", "drop", "succeeded", "AlreadyAbsent"));

            if (dbAbsent && roleAbsent && !findings.Any(f => f.Outcome == "failed")) OwnedDatabaseRegistry.Delete(record, registryDirectory);
            return findings;
        }
        finally { if (leaseLock is not null) OwnedDatabaseRegistry.ReleaseExclusiveLock(leaseLock, record.LeaseId, registryDirectory); }
    }

    private static async Task<(bool Exists, long Oid, string? Comment, long OwnerOid)> FindDatabaseAsync(NpgsqlConnection connection, string name, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT oid::bigint, shobj_description(oid, 'pg_database'), datdba::bigint FROM pg_database WHERE datname = @name", connection) { CommandTimeout = 5 };
        command.Parameters.AddWithValue("name", name);
        await using var reader = await command.ExecuteReaderAsync(ct).WaitAsync(ResourceTimeout);
        return await reader.ReadAsync(ct) ? (true, reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt64(2)) : (false, 0, null, 0);
    }

    private static async Task DropDatabaseAsync(NpgsqlConnection connection, string name, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"DROP DATABASE {OwnedDatabaseLease.QuoteIdentifier(name)} WITH (FORCE)", connection)
        {
            CommandTimeout = (int)DatabaseDropTimeout.TotalSeconds
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static bool ValidIdentity(OwnedDatabaseRecord record) => Guid.TryParseExact(record.RunnerRunId, "N", out _) && Guid.TryParseExact(record.LeaseId, "N", out _) && record.DatabaseName == $"bbtest_{record.LeaseId}" && record.RoleName == $"bbrun_{record.LeaseId}" && !string.IsNullOrWhiteSpace(record.Nonce) && !string.IsNullOrWhiteSpace(record.ServerIdentity);
    private static CleanupFinding Finding(OwnedDatabaseRecord r, string resource, string action, string outcome, string reason, string? sqlState = null) => new(r.RunnerRunId, r.LeaseId, resource, action, outcome, reason, sqlState);
    private static string Reason(Exception e) => e switch { TimeoutException => "CleanupTimeout", OperationCanceledException => "CleanupTimeout", PostgresException p => $"PostgresError:{p.SqlState}", NpgsqlException => "ConnectionFailure", _ => "CleanupFailed" };
    private static string? SqlState(Exception e) => e is PostgresException p ? p.SqlState : e.InnerException is PostgresException inner ? inner.SqlState : null;
    private static bool IsSameProcessRunning(int processId, long expectedStartUtcTicks)
    {
        try { using var process = Process.GetProcessById(processId); return OwnedDatabaseLease.GetProcessStartTicks(process) == expectedStartUtcTicks; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }
}
