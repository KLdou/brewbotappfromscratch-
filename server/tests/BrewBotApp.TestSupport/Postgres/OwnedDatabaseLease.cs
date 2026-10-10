using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public sealed class OwnedDatabaseLease : IAsyncDisposable
{
    private readonly TestDatabaseSettings settings;
    private FileStream? leaseLock;
    private bool disposed;

    private OwnedDatabaseLease(
        TestDatabaseSettings settings,
        OwnedDatabaseRecord record,
        NpgsqlDataSource migration,
        NpgsqlDataSource runtime,
        FileStream leaseLock
    )
    {
        this.settings = settings;
        Record = record;
        MigrationDataSource = migration;
        RuntimeDataSource = runtime;
        this.leaseLock = leaseLock;
    }

    internal OwnedDatabaseRecord Record { get; private set; }
    public string LeaseId => Record.LeaseId;
    public string DatabaseName => Record.DatabaseName;
    public string RoleName => Record.RoleName;
    public string ServerIdentity => Record.ServerIdentity;
    public NpgsqlDataSource MigrationDataSource { get; }
    public NpgsqlDataSource RuntimeDataSource { get; }

    public static Task<OwnedDatabaseLease> CreateAsync(
        TestDatabaseSettings settings,
        string runnerRunId,
        CancellationToken cancellationToken = default
    ) => CreateWithStageObserverAsync(settings, runnerRunId, null, cancellationToken);

    internal static async Task<OwnedDatabaseLease> CreateWithStageObserverAsync(
        TestDatabaseSettings settings,
        string runnerRunId,
        Func<string, OwnedDatabaseRecord, Task>? stageObserver,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParseExact(runnerRunId, "N", out _))
        {
            throw new ArgumentException(
                "Runner run ID must be a compact GUID.",
                nameof(runnerRunId)
            );
        }

        var leaseId = Guid.NewGuid().ToString("N");
        var database = $"bbtest_{leaseId}";
        var role = $"bbrun_{leaseId}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var lockFile = OwnedDatabaseRegistry.AcquireExclusiveLock(leaseId);
        NpgsqlDataSource? migration = null;
        NpgsqlDataSource? runtime = null;
        OwnedDatabaseRecord? record = null;
        var stage = "admin_connect";
        var stageTimer = Stopwatch.StartNew();
        void CompleteStage(string nextStage)
        {
            OwnedDatabaseDiagnostics.Record(
                "owned_database_create",
                stage,
                "succeeded",
                stageTimer.Elapsed
            );
            stage = nextStage;
            stageTimer.Restart();
        }
        try
        {
            var boundedAdmin = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString)
            {
                Timeout = 10,
                CommandTimeout = 10,
            };
            await using var admin = new NpgsqlConnection(boundedAdmin.ConnectionString);
            await admin.OpenAsync(cancellationToken);
            var server = await GetServerIdentityAsync(admin, cancellationToken);
            CompleteStage("role_create");
            var owner = Process.GetCurrentProcess();
            var now = DateTimeOffset.UtcNow;
            var runner = GetRunnerIdentity(owner);
            record = new OwnedDatabaseRecord(
                runnerRunId,
                leaseId,
                database,
                role,
                null,
                null,
                nonce,
                server,
                Environment.ProcessId,
                GetProcessStartTicks(owner),
                runner.ProcessId,
                runner.StartTicks,
                now,
                OwnedDatabaseStages.IntentSaved
            );
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            var marker = Marker(record);
            await using (var tx = await admin.BeginTransactionAsync(cancellationToken))
            {
                await ExecuteAsync(
                    admin,
                    $"CREATE ROLE {QuoteIdentifier(role)} NOLOGIN",
                    cancellationToken,
                    tx
                );
                await ExecuteAsync(
                    admin,
                    $"COMMENT ON ROLE {QuoteIdentifier(role)} IS '{marker}'",
                    cancellationToken,
                    tx
                );
                var roleOid = await ScalarLongAsync(
                    admin,
                    "SELECT oid::bigint FROM pg_roles WHERE rolname = @name",
                    role,
                    cancellationToken,
                    tx
                );
                record = record with { RoleOid = roleOid, Stage = "RoleCommitPending" };
                OwnedDatabaseRegistry.Save(record);
                await tx.CommitAsync(cancellationToken);
            }
            record = record with { Stage = OwnedDatabaseStages.RoleCommitted };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("database_create");
            record = record with { Stage = "DatabaseCreatePending" };
            OwnedDatabaseRegistry.Save(record);
            await using (
                var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                    server,
                    cancellationToken
                )
            )
            {
                var databaseCreateTimer = Stopwatch.StartNew();
                try
                {
                    await ExecuteAsync(
                        admin,
                        $"CREATE DATABASE {QuoteIdentifier(database)} OWNER {QuoteIdentifier(role)}",
                        cancellationToken,
                        commandTimeoutSeconds: 60
                    );
                    OwnedDatabaseDiagnostics.Record(
                        "owned_database_maintenance",
                        "create_database_command",
                        "succeeded",
                        databaseCreateTimer.Elapsed
                    );
                }
                catch (Exception exception)
                {
                    OwnedDatabaseDiagnostics.Record(
                        "owned_database_maintenance",
                        "create_database_command",
                        "failed",
                        databaseCreateTimer.Elapsed,
                        exception
                    );
                    throw;
                }
            }
            record = record with { Stage = OwnedDatabaseStages.DatabaseCreated };
            OwnedDatabaseRegistry.Save(record);
            CompleteStage("database_created_observer");
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("database_mark");
            var databaseOid = await ScalarLongAsync(
                admin,
                "SELECT oid::bigint FROM pg_database WHERE datname = @name AND datdba = @owner",
                database,
                cancellationToken,
                ownerOid: record.RoleOid
            );
            await ExecuteAsync(
                admin,
                $"COMMENT ON DATABASE {QuoteIdentifier(database)} IS '{marker}'",
                cancellationToken
            );
            record = record with
            {
                DatabaseOid = databaseOid,
                Stage = OwnedDatabaseStages.DatabaseMarked,
            };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("owner_transfer");
            record = record with { Stage = "OwnerTransferPending" };
            OwnedDatabaseRegistry.Save(record);
            await ExecuteAsync(
                admin,
                $"ALTER DATABASE {QuoteIdentifier(database)} OWNER TO CURRENT_USER",
                cancellationToken
            );
            record = record with { Stage = OwnedDatabaseStages.OwnerTransferred };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("database_grants");
            await ExecuteAsync(
                admin,
                $"REVOKE ALL ON DATABASE {QuoteIdentifier(database)} FROM PUBLIC",
                cancellationToken
            );
            await ExecuteAsync(
                admin,
                $"GRANT CONNECT ON DATABASE {QuoteIdentifier(database)} TO {QuoteIdentifier(role)}",
                cancellationToken
            );
            record = record with { Stage = OwnedDatabaseStages.RuntimeGranted };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("public_schema_grants");
            var adminBuilder = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString)
            {
                Database = database,
            };
            await using (var dbAdmin = new NpgsqlConnection(adminBuilder.ConnectionString))
            {
                await dbAdmin.OpenAsync(cancellationToken);
                await ExecuteAsync(
                    dbAdmin,
                    "REVOKE CREATE ON SCHEMA public FROM PUBLIC",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    $"GRANT USAGE ON SCHEMA public TO {QuoteIdentifier(role)}",
                    cancellationToken
                );
            }

            CompleteStage("runtime_login");
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            record = record with { Stage = "RuntimeLoginPending" };
            OwnedDatabaseRegistry.Save(record);
            await ExecuteAsync(
                admin,
                $"ALTER ROLE {QuoteIdentifier(role)} LOGIN PASSWORD '{password}'",
                cancellationToken
            );
            record = record with { Stage = OwnedDatabaseStages.RuntimeEnabled };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            adminBuilder.Pooling = true;
            migration = NpgsqlDataSource.Create(adminBuilder.ConnectionString);
            var runtimeBuilder = new NpgsqlConnectionStringBuilder(adminBuilder.ConnectionString)
            {
                Username = role,
                Password = password,
            };
            runtime = NpgsqlDataSource.Create(runtimeBuilder.ConnectionString);
            record = record with { Stage = OwnedDatabaseStages.Ready };
            OwnedDatabaseRegistry.Save(record);
            if (stageObserver is not null)
            {
                await stageObserver(record.Stage, record);
            }

            CompleteStage("ready_complete");
            return new OwnedDatabaseLease(settings, record, migration, runtime, lockFile);
        }
        catch (Exception primary)
        {
            OwnedDatabaseDiagnostics.Record(
                "owned_database_create",
                stage,
                "failed",
                stageTimer.Elapsed,
                primary
            );
            var cleanupTimer = Stopwatch.StartNew();
            var findings = await RunCleanupStepsAsync(
                () => runtime is null ? ValueTask.CompletedTask : runtime.DisposeAsync(),
                () => migration is null ? ValueTask.CompletedTask : migration.DisposeAsync(),
                () =>
                    record is null
                        ? Task.CompletedTask
                        : OwnedDatabaseCleanup.CleanupAsync(
                            settings,
                            record,
                            true,
                            true,
                            CancellationToken.None
                        ),
                () => OwnedDatabaseRegistry.ReleaseExclusiveLock(lockFile, leaseId),
                TimeSpan.FromSeconds(10),
                runnerRunId,
                leaseId
            );
            if (findings.Count > 0)
            {
                primary.Data["OwnedCleanupFindings"] = JsonSerializer.Serialize(findings);
            }

            foreach (var finding in findings)
            {
                OwnedDatabaseDiagnostics.Record(
                    "owned_database_cleanup",
                    $"{finding.Resource}.{finding.Action}",
                    finding.Outcome,
                    cleanupTimer.Elapsed,
                    finding.Outcome == "failed" ? new CleanupFindingException(finding) : null
                );
            }
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        var cleanupTimer = Stopwatch.StartNew();
        var findings = await RunCleanupStepsAsync(
            () => RuntimeDataSource.DisposeAsync(),
            () => MigrationDataSource.DisposeAsync(),
            () =>
                OwnedDatabaseCleanup.CleanupAsync(
                    this.settings,
                    Record,
                    true,
                    true,
                    CancellationToken.None
                ),
            () =>
            {
                if (this.leaseLock is null)
                {
                    return;
                }

                OwnedDatabaseRegistry.ReleaseExclusiveLock(this.leaseLock, LeaseId);
                this.leaseLock = null;
            },
            TimeSpan.FromSeconds(10),
            Record.RunnerRunId,
            LeaseId
        );
        foreach (var finding in findings)
        {
            OwnedDatabaseDiagnostics.Record(
                "owned_database_cleanup",
                $"{finding.Resource}.{finding.Action}",
                finding.Outcome,
                cleanupTimer.Elapsed,
                finding.Outcome == "failed" ? new CleanupFindingException(finding) : null
            );
        }
        if (findings.Count > 0)
        {
            throw new AggregateException(
                "Owned PostgreSQL lease cleanup reported failures.",
                findings.Select(finding => new CleanupFindingException(finding))
            );
        }
    }

    internal static async Task<IReadOnlyList<CleanupFinding>> RunCleanupStepsAsync(
        Func<ValueTask> runtimeDispose,
        Func<ValueTask> migrationDispose,
        Func<Task> resourceCleanup,
        Action releaseLock,
        TimeSpan stepTimeout,
        string runnerRunId = "unknown",
        string leaseId = "unknown"
    )
    {
        var findings = new List<CleanupFinding>();
        await AttemptAsync(
            "runtime-pool",
            "dispose",
            () => runtimeDispose().AsTask(),
            stepTimeout,
            findings,
            runnerRunId,
            leaseId
        );
        await AttemptAsync(
            "migration-pool",
            "dispose",
            () => migrationDispose().AsTask(),
            stepTimeout,
            findings,
            runnerRunId,
            leaseId
        );
        // Bound owned cleanup for 45s of verification, 300s of queueing, 15s revalidation, 90s DROP, and 15s role cleanup, with margin.
        var resourceCleanupTimeout = TimeSpan.FromTicks(checked(stepTimeout.Ticks * 50));
        await AttemptAsync(
            "owned-resources",
            "cleanup",
            resourceCleanup,
            resourceCleanupTimeout,
            findings,
            runnerRunId,
            leaseId
        );
        await AttemptAsync(
            "lease-lock",
            "release",
            () =>
            {
                releaseLock();
                return Task.CompletedTask;
            },
            stepTimeout,
            findings,
            runnerRunId,
            leaseId
        );
        return findings;
    }

    private static async Task AttemptAsync(
        string resource,
        string action,
        Func<Task> operation,
        TimeSpan timeout,
        ICollection<CleanupFinding> findings,
        string runnerRunId,
        string leaseId
    )
    {
        try
        {
            await operation().WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            findings.Add(new(runnerRunId, leaseId, resource, action, "failed", "CleanupTimeout"));
        }
        catch (OperationCanceledException)
        {
            findings.Add(new(runnerRunId, leaseId, resource, action, "failed", "CleanupCancelled"));
        }
        catch (AggregateException aggregate) when (resource == "owned-resources")
        {
            foreach (var inner in aggregate.Flatten().InnerExceptions)
            {
                if (inner is CleanupFindingException structured)
                {
                    var source = structured.Finding;
                    findings.Add(
                        new(
                            runnerRunId,
                            leaseId,
                            source.Resource,
                            source.Action,
                            source.Outcome,
                            source.ReasonCode,
                            source.SqlState
                        )
                    );
                }
                else
                {
                    findings.Add(
                        new(runnerRunId, leaseId, resource, action, "failed", "CleanupFailed")
                    );
                }
            }
        }
        catch (Exception exception)
        {
            var reason =
                exception is Npgsql.PostgresException ? "PostgresError"
                : exception is Npgsql.NpgsqlException ? "ConnectionFailure"
                : "CleanupFailed";
            var sqlState = GetSqlState(exception);
            findings.Add(new(runnerRunId, leaseId, resource, action, "failed", reason, sqlState));
        }
    }

    private static string? GetSqlState(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return postgres.SqlState;
            }
        }

        return null;
    }

    private static (int ProcessId, long StartTicks) GetRunnerIdentity(Process owner)
    {
        var processIdText = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUNNER_PID");
        var startTicksText = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_RUNNER_START_UTC_TICKS"
        );
        return
            int.TryParse(processIdText, out var processId)
            && processId > 0
            && long.TryParse(startTicksText, out var startTicks)
            && startTicks > 0
            ? (processId, startTicks)
            : (owner.Id, GetProcessStartTicks(owner));
    }

    internal static string Marker(OwnedDatabaseRecord record) =>
        $"BrewBotAppOwned:v1:{record.LeaseId}:{record.Nonce}";

    internal static string QuoteIdentifier(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    internal static long GetProcessStartTicks(Process process) =>
        process.StartTime.ToUniversalTime().Ticks;

    internal static async Task<string> GetServerIdentityAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT system_identifier::text FROM pg_control_system()",
            connection
        )
        {
            CommandTimeout = 10,
        };
        return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    internal static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        CancellationToken ct,
        NpgsqlTransaction? transaction = null,
        int commandTimeoutSeconds = 10
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction)
        {
            CommandTimeout = commandTimeoutSeconds,
        };
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<(long Oid, string? Comment)> GetRoleOwnershipAsync(
        NpgsqlConnection connection,
        string name,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT oid::bigint, shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name",
            connection
        )
        {
            CommandTimeout = 10,
        };
        command.Parameters.AddWithValue("name", name);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? (reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1))
            : (0, null);
    }

    private static async Task<long> ScalarLongAsync(
        NpgsqlConnection connection,
        string sql,
        string name,
        CancellationToken ct,
        NpgsqlTransaction? transaction = null,
        long? ownerOid = null
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction)
        {
            CommandTimeout = 10,
        };
        command.Parameters.AddWithValue("name", name);
        if (ownerOid.HasValue)
        {
            command.Parameters.AddWithValue("owner", ownerOid.Value);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }
}
