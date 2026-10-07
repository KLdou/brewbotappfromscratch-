using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public sealed class OwnedDatabaseLease : IAsyncDisposable
{
    private readonly TestDatabaseSettings _settings;
    private FileStream? _leaseLock;
    private bool _disposed;

    private OwnedDatabaseLease(TestDatabaseSettings settings, OwnedDatabaseRecord record, NpgsqlDataSource migration, NpgsqlDataSource runtime, FileStream leaseLock)
    {
        _settings = settings;
        Record = record;
        MigrationDataSource = migration;
        RuntimeDataSource = runtime;
        _leaseLock = leaseLock;
    }

    internal OwnedDatabaseRecord Record { get; private set; }
    public string LeaseId => Record.LeaseId;
    public string DatabaseName => Record.DatabaseName;
    public string RoleName => Record.RoleName;
    public NpgsqlDataSource MigrationDataSource { get; }
    public NpgsqlDataSource RuntimeDataSource { get; }

    public static Task<OwnedDatabaseLease> CreateAsync(TestDatabaseSettings settings, string runnerRunId, CancellationToken cancellationToken = default) =>
        CreateWithStageObserverAsync(settings, runnerRunId, null, cancellationToken);

    internal static async Task<OwnedDatabaseLease> CreateWithStageObserverAsync(
        TestDatabaseSettings settings,
        string runnerRunId,
        Func<string, OwnedDatabaseRecord, Task>? stageObserver,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParseExact(runnerRunId, "N", out _))
        {
            throw new ArgumentException("Runner run ID must be a compact GUID.", nameof(runnerRunId));
        }

        var leaseId = Guid.NewGuid().ToString("N");
        var database = $"bbtest_{leaseId}";
        var role = $"bbrun_{leaseId}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var lockFile = OwnedDatabaseRegistry.AcquireExclusiveLock(leaseId);
        NpgsqlDataSource? migration = null;
        NpgsqlDataSource? runtime = null;
        OwnedDatabaseRecord? record = null;
        try
        {
            var boundedAdmin = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString) { Timeout = 10, CommandTimeout = 10 };
            await using var admin = new NpgsqlConnection(boundedAdmin.ConnectionString);
            await admin.OpenAsync(cancellationToken);
            var server = await GetServerIdentityAsync(admin, cancellationToken);
            var owner = Process.GetCurrentProcess();
            var now = DateTimeOffset.UtcNow;
            var runner = GetRunnerIdentity(owner);
            record = new OwnedDatabaseRecord(runnerRunId, leaseId, database, role, null, null, nonce, server,
                Environment.ProcessId, GetProcessStartTicks(owner), runner.ProcessId, runner.StartTicks, now, OwnedDatabaseStages.IntentSaved);
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            var marker = Marker(record);
            await using (var tx = await admin.BeginTransactionAsync(cancellationToken))
            {
                await ExecuteAsync(admin, $"CREATE ROLE {QuoteIdentifier(role)} NOLOGIN", cancellationToken, tx);
                await ExecuteAsync(admin, $"COMMENT ON ROLE {QuoteIdentifier(role)} IS '{marker}'", cancellationToken, tx);
                var roleOid = await ScalarLongAsync(admin, "SELECT oid::bigint FROM pg_roles WHERE rolname = @name", role, cancellationToken, tx);
                record = record with { RoleOid = roleOid, Stage = "RoleCommitPending" };
                OwnedDatabaseRegistry.Save(record);
                await tx.CommitAsync(cancellationToken);
            }
            record = record with { Stage = OwnedDatabaseStages.RoleCommitted };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            record = record with { Stage = "DatabaseCreatePending" };
            OwnedDatabaseRegistry.Save(record);
            await ExecuteAsync(admin, $"CREATE DATABASE {QuoteIdentifier(database)} OWNER {QuoteIdentifier(role)}", cancellationToken);
            record = record with { Stage = OwnedDatabaseStages.DatabaseCreated };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            var databaseOid = await ScalarLongAsync(admin, "SELECT oid::bigint FROM pg_database WHERE datname = @name AND datdba = @owner", database, cancellationToken, ownerOid: record.RoleOid);
            await ExecuteAsync(admin, $"COMMENT ON DATABASE {QuoteIdentifier(database)} IS '{marker}'", cancellationToken);
            record = record with { DatabaseOid = databaseOid, Stage = OwnedDatabaseStages.DatabaseMarked };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            record = record with { Stage = "OwnerTransferPending" };
            OwnedDatabaseRegistry.Save(record);
            await ExecuteAsync(admin, $"ALTER DATABASE {QuoteIdentifier(database)} OWNER TO CURRENT_USER", cancellationToken);
            record = record with { Stage = OwnedDatabaseStages.OwnerTransferred };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            await ExecuteAsync(admin, $"REVOKE ALL ON DATABASE {QuoteIdentifier(database)} FROM PUBLIC", cancellationToken);
            await ExecuteAsync(admin, $"GRANT CONNECT ON DATABASE {QuoteIdentifier(database)} TO {QuoteIdentifier(role)}", cancellationToken);
            record = record with { Stage = OwnedDatabaseStages.RuntimeGranted };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            var adminBuilder = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString) { Database = database };
            await using (var dbAdmin = new NpgsqlConnection(adminBuilder.ConnectionString))
            {
                await dbAdmin.OpenAsync(cancellationToken);
                await ExecuteAsync(dbAdmin, "REVOKE CREATE ON SCHEMA public FROM PUBLIC", cancellationToken);
                await ExecuteAsync(dbAdmin, $"GRANT USAGE ON SCHEMA public TO {QuoteIdentifier(role)}", cancellationToken);
            }

            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            record = record with { Stage = "RuntimeLoginPending" };
            OwnedDatabaseRegistry.Save(record);
            await ExecuteAsync(admin, $"ALTER ROLE {QuoteIdentifier(role)} LOGIN PASSWORD '{password}'", cancellationToken);
            record = record with { Stage = OwnedDatabaseStages.RuntimeEnabled };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);

            adminBuilder.Pooling = true;
            migration = NpgsqlDataSource.Create(adminBuilder.ConnectionString);
            var runtimeBuilder = new NpgsqlConnectionStringBuilder(adminBuilder.ConnectionString) { Username = role, Password = password };
            runtime = NpgsqlDataSource.Create(runtimeBuilder.ConnectionString);
            record = record with { Stage = OwnedDatabaseStages.Ready };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null) await stageObserver(record.Stage, record);
            return new OwnedDatabaseLease(settings, record, migration, runtime, lockFile);
        }
        catch (Exception primary)
        {
            var findings = await RunCleanupStepsAsync(
                () => runtime is null ? ValueTask.CompletedTask : runtime.DisposeAsync(),
                () => migration is null ? ValueTask.CompletedTask : migration.DisposeAsync(),
                () => record is null ? Task.CompletedTask : OwnedDatabaseCleanup.CleanupAsync(settings, record, true, true, CancellationToken.None),
                () => OwnedDatabaseRegistry.ReleaseExclusiveLock(lockFile, leaseId),
                TimeSpan.FromSeconds(10), runnerRunId, leaseId);
            if (findings.Count > 0) primary.Data["OwnedCleanupFindings"] = JsonSerializer.Serialize(findings);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        var findings = await RunCleanupStepsAsync(
            () => RuntimeDataSource.DisposeAsync(),
            () => MigrationDataSource.DisposeAsync(),
            () => OwnedDatabaseCleanup.CleanupAsync(_settings, Record, true, true, CancellationToken.None),
            () =>
            {
                if (_leaseLock is null) return;
                OwnedDatabaseRegistry.ReleaseExclusiveLock(_leaseLock, LeaseId);
                _leaseLock = null;
            },
            TimeSpan.FromSeconds(10), Record.RunnerRunId, LeaseId);
        if (findings.Count > 0)
        {
            throw new AggregateException("Owned PostgreSQL lease cleanup reported failures.", findings.Select(finding =>
                new InvalidOperationException($"{finding.Resource}:{finding.Action}:{finding.ReasonCode}")));
        }
    }

    internal static async Task<IReadOnlyList<CleanupFinding>> RunCleanupStepsAsync(
        Func<ValueTask> runtimeDispose,
        Func<ValueTask> migrationDispose,
        Func<Task> resourceCleanup,
        Action releaseLock,
        TimeSpan stepTimeout,
        string runnerRunId = "unknown",
        string leaseId = "unknown")
    {
        var findings = new List<CleanupFinding>();
        await AttemptAsync("runtime-pool", "dispose", () => runtimeDispose().AsTask(), stepTimeout, findings, runnerRunId, leaseId);
        await AttemptAsync("migration-pool", "dispose", () => migrationDispose().AsTask(), stepTimeout, findings, runnerRunId, leaseId);
        var resourceCleanupTimeout = TimeSpan.FromTicks(checked(stepTimeout.Ticks * 10));
        await AttemptAsync("owned-resources", "cleanup", resourceCleanup, resourceCleanupTimeout, findings, runnerRunId, leaseId);
        await AttemptAsync("lease-lock", "release", () =>
        {
            releaseLock();
            return Task.CompletedTask;
        }, stepTimeout, findings, runnerRunId, leaseId);
        return findings;
    }

    private static async Task AttemptAsync(string resource, string action, Func<Task> operation, TimeSpan timeout,
        ICollection<CleanupFinding> findings, string runnerRunId, string leaseId)
    {
        try { await operation().WaitAsync(timeout); }
        catch (TimeoutException) { findings.Add(new(runnerRunId, leaseId, resource, action, "failed", "CleanupTimeout")); }
        catch (OperationCanceledException) { findings.Add(new(runnerRunId, leaseId, resource, action, "failed", "CleanupCancelled")); }
        catch (AggregateException aggregate) when (resource == "owned-resources")
        {
            foreach (var inner in aggregate.Flatten().InnerExceptions)
            {
                var parts = inner.Message.Split(':');
                if (parts.Length >= 2 && (parts[0] is "database" or "role" or "server" or "registry"))
                {
                    var reason = parts[1] is "OwnershipMismatch" or "CleanupTimeout" or "CleanupFailed" or "ConnectionFailure" or "ServerIdentityMismatch" or "OwnershipRecordInvalid"
                        ? parts[1]
                        : "CleanupFailed";
                    var sqlState = parts.Length >= 3 && parts[2].Length == 5 && parts[2].All(char.IsAsciiLetterOrDigit) ? parts[2] : null;
                    findings.Add(new(runnerRunId, leaseId, parts[0], action, "failed", reason, sqlState));
                }
                else
                {
                    findings.Add(new(runnerRunId, leaseId, resource, action, "failed", "CleanupFailed"));
                }
            }
        }
        catch (Exception exception)
        {
            var reason = exception is Npgsql.PostgresException postgres ? $"PostgresError:{postgres.SqlState}"
                : exception is Npgsql.NpgsqlException ? "ConnectionFailure"
                : "CleanupFailed";
            var sqlState = exception is Npgsql.PostgresException direct ? direct.SqlState
                : exception.InnerException is Npgsql.PostgresException inner ? inner.SqlState
                : null;
            findings.Add(new(runnerRunId, leaseId, resource, action, "failed", reason, sqlState));
        }
    }

    private static (int ProcessId, long StartTicks) GetRunnerIdentity(Process owner)
    {
        var processIdText = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUNNER_PID");
        var startTicksText = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUNNER_START_UTC_TICKS");
        return int.TryParse(processIdText, out var processId) && processId > 0
            && long.TryParse(startTicksText, out var startTicks) && startTicks > 0
            ? (processId, startTicks)
            : (owner.Id, GetProcessStartTicks(owner));
    }

    internal static string Marker(OwnedDatabaseRecord record) => $"BrewBotAppOwned:v1:{record.LeaseId}:{record.Nonce}";
    internal static string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    internal static long GetProcessStartTicks(Process process) => process.StartTime.ToUniversalTime().Ticks;

    internal static async Task<string> GetServerIdentityAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT system_identifier::text FROM pg_control_system()", connection) { CommandTimeout = 10 };
        return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    internal static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 10 };
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<(long Oid, string? Comment)> GetRoleOwnershipAsync(NpgsqlConnection connection, string name, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT oid::bigint, shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name", connection) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("name", name);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1)) : (0, null);
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql, string name, CancellationToken ct, NpgsqlTransaction? transaction = null, long? ownerOid = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("name", name);
        if (ownerOid.HasValue) command.Parameters.AddWithValue("owner", ownerOid.Value);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }
}
