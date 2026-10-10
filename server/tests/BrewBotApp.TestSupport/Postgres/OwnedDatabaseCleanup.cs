using System.Diagnostics;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public sealed record CleanupFinding(
    string RunnerRunId,
    string LeaseId,
    string Resource,
    string Action,
    string Outcome,
    string ReasonCode,
    string? SqlState = null
);

public sealed record CleanupReport(IReadOnlyList<CleanupFinding> Findings)
{
    public bool HasFailures => Findings.Any(f => f.Outcome == "failed");
}

public sealed class CleanupFindingException : Exception
{
    public CleanupFindingException(CleanupFinding finding)
        : base(
            $"Owned PostgreSQL cleanup failed for {finding.Resource} during {finding.Action} ({finding.ReasonCode})."
        )
    {
        Finding = finding;
    }

    public CleanupFinding Finding { get; }
}

public static class OwnedDatabaseCleanup
{
    private static readonly TimeSpan resourceTimeout = TimeSpan.FromSeconds(15);

    // PostgreSQL may spend a measured checkpoint interval inside DROP DATABASE; keep this bounded admin budget scoped to DROP.
    private static readonly TimeSpan databaseDropTimeout = TimeSpan.FromSeconds(90);

    public static Task<CleanupReport> CleanupStaleAsync(
        TestDatabaseSettings settings,
        CancellationToken cancellationToken = default
    ) => CleanupStaleAsync(settings, null, cancellationToken);

    internal static async Task<CleanupReport> CleanupStaleAsync(
        TestDatabaseSettings settings,
        string? registryDirectory,
        CancellationToken cancellationToken = default
    )
    {
        var findings = new List<CleanupFinding>();
        foreach (var entry in OwnedDatabaseRegistry.ReadEntries(registryDirectory))
        {
            var record = entry.Record;
            if (entry.ErrorCode is not null || record is null)
            {
                findings.Add(
                    new(
                        "unknown",
                        Path.GetFileNameWithoutExtension(entry.SourcePath),
                        "registry",
                        "read",
                        "failed",
                        entry.ErrorCode ?? "RegistryInvalid"
                    )
                );
                continue;
            }
            if (IsSameProcessRunning(record.OwnerProcessId, record.OwnerProcessStartUtcTicks))
            {
                findings.Add(Finding(record, "lease", "skip", "skipped", "WorkerStillActive"));
                continue;
            }
            try
            {
                findings.AddRange(
                    await CleanupRecordAsync(
                        settings,
                        record,
                        false,
                        false,
                        registryDirectory,
                        cancellationToken
                    )
                );
            }
            catch (Exception ex)
            {
                findings.Add(
                    Finding(record, "server", "verify", "failed", Reason(ex), SqlState(ex))
                );
            }
        }
        return new CleanupReport(findings);
    }

    internal static async Task CleanupAsync(
        TestDatabaseSettings settings,
        OwnedDatabaseRecord record,
        bool allowCurrentWorker,
        bool lockAlreadyHeld,
        CancellationToken cancellationToken = default
    )
    {
        var report = await CleanupRecordAsync(
            settings,
            record,
            allowCurrentWorker,
            lockAlreadyHeld,
            null,
            cancellationToken
        );
        var failures = report.Where(f => f.Outcome == "failed").ToArray();
        if (failures.Length != 0)
        {
            throw new AggregateException(
                "Owned PostgreSQL cleanup failed.",
                failures.Select(f => new CleanupFindingException(f))
            );
        }
    }

    private static async Task<IReadOnlyList<CleanupFinding>> CleanupRecordAsync(
        TestDatabaseSettings settings,
        OwnedDatabaseRecord record,
        bool allowCurrentWorker,
        bool lockAlreadyHeld,
        string? registryDirectory,
        CancellationToken cancellationToken
    )
    {
        var findings = new List<CleanupFinding>();
        if (!ValidIdentity(record))
        {
            return [Finding(record, "registry", "verify", "failed", "OwnershipRecordInvalid")];
        }

        if (
            !allowCurrentWorker
            && IsSameProcessRunning(record.OwnerProcessId, record.OwnerProcessStartUtcTicks)
        )
        {
            return [Finding(record, "lease", "skip", "skipped", "WorkerStillActive")];
        }

        FileStream? leaseLock = null;
        try
        {
            if (!lockAlreadyHeld)
            {
                try
                {
                    leaseLock = OwnedDatabaseRegistry.AcquireExclusiveLock(
                        record.LeaseId,
                        registryDirectory
                    );
                }
                catch (IOException)
                {
                    return [Finding(record, "lease", "skip", "skipped", "LeaseLocked")];
                }
            }

            var builder = new NpgsqlConnectionStringBuilder(settings.AdminConnectionString)
            {
                Timeout = 5,
                CommandTimeout = 5,
                Pooling = false,
            };
            string server;
            try
            {
                await using var verify = new NpgsqlConnection(builder.ConnectionString);
                using var timeout = new CancellationTokenSource(resourceTimeout);
                await verify.OpenAsync(timeout.Token).WaitAsync(resourceTimeout);
                server = await OwnedDatabaseLease
                    .GetServerIdentityAsync(verify, timeout.Token)
                    .WaitAsync(resourceTimeout);
            }
            catch (Exception ex)
            {
                return [Finding(record, "server", "verify", "failed", Reason(ex), SqlState(ex))];
            }
            if (!string.Equals(server, record.ServerIdentity, StringComparison.Ordinal))
            {
                return [Finding(record, "server", "verify", "failed", "ServerIdentityMismatch")];
            }

            var roleVerified = false;
            var roleAbsent = false;
            try
            {
                using var timeout = new CancellationTokenSource(resourceTimeout);
                await using var connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(timeout.Token).WaitAsync(resourceTimeout);
                var role = await OwnedDatabaseLease
                    .GetRoleOwnershipAsync(connection, record.RoleName, timeout.Token)
                    .WaitAsync(resourceTimeout);
                if (role.Oid == 0)
                {
                    roleAbsent = true;
                }
                else if (
                    record.RoleOid.HasValue
                    && role.Oid == record.RoleOid
                    && role.Comment == OwnedDatabaseLease.Marker(record)
                )
                {
                    roleVerified = true;
                }
                else
                {
                    findings.Add(Finding(record, "role", "verify", "failed", "OwnershipMismatch"));
                }
            }
            catch (Exception ex)
            {
                findings.Add(Finding(record, "role", "verify", "failed", Reason(ex), SqlState(ex)));
            }

            var dbAbsent = false;
            var dbVerified = false;
            try
            {
                using var timeout = new CancellationTokenSource(resourceTimeout);
                await using var connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(timeout.Token).WaitAsync(resourceTimeout);
                var db = await FindDatabaseAsync(connection, record.DatabaseName, timeout.Token)
                    .WaitAsync(resourceTimeout);
                if (!db.Exists)
                {
                    dbAbsent = true;
                }
                else if (
                    record.DatabaseOid.HasValue
                    && db.Oid == record.DatabaseOid
                    && db.Comment == OwnedDatabaseLease.Marker(record)
                )
                {
                    dbVerified = true;
                }
                else if (
                    !record.DatabaseOid.HasValue
                    && record.RoleOid.HasValue
                    && roleVerified
                    && db.OwnerOid == record.RoleOid
                )
                {
                    await OwnedDatabaseLease
                        .ExecuteAsync(
                            connection,
                            $"COMMENT ON DATABASE {OwnedDatabaseLease.QuoteIdentifier(record.DatabaseName)} IS '{OwnedDatabaseLease.Marker(record)}'",
                            timeout.Token
                        )
                        .WaitAsync(resourceTimeout);
                    record = record with
                    {
                        DatabaseOid = db.Oid,
                        Stage = OwnedDatabaseStages.DatabaseMarked,
                    };
                    OwnedDatabaseRegistry.Save(record, registryDirectory);
                    dbVerified = true;
                }
                else
                {
                    findings.Add(
                        Finding(record, "database", "verify", "failed", "OwnershipMismatch")
                    );
                }
            }
            catch (Exception ex)
            {
                findings.Add(
                    Finding(record, "database", "verify", "failed", Reason(ex), SqlState(ex))
                );
            }

            if (dbVerified)
            {
                OwnedDatabaseMaintenanceGate? gate = null;
                try
                {
                    gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                        record.ServerIdentity,
                        cancellationToken
                    );
                    var revalidationTimer = Stopwatch.StartNew();
                    try
                    {
                        using var timeout = new CancellationTokenSource(resourceTimeout);
                        await using var verify = new NpgsqlConnection(builder.ConnectionString);
                        await verify.OpenAsync(timeout.Token).WaitAsync(resourceTimeout);
                        var currentServer = await OwnedDatabaseLease
                            .GetServerIdentityAsync(verify, timeout.Token)
                            .WaitAsync(resourceTimeout);
                        if (
                            !string.Equals(
                                currentServer,
                                record.ServerIdentity,
                                StringComparison.Ordinal
                            )
                        )
                        {
                            findings.Add(
                                Finding(
                                    record,
                                    "database",
                                    "revalidate",
                                    "failed",
                                    "ServerIdentityMismatch"
                                )
                            );
                            OwnedDatabaseDiagnostics.Record(
                                "owned_database_cleanup",
                                "database_revalidate_after_queue",
                                "failed",
                                revalidationTimer.Elapsed
                            );
                        }
                        else
                        {
                            var currentDatabase = await FindDatabaseAsync(
                                    verify,
                                    record.DatabaseName,
                                    timeout.Token
                                )
                                .WaitAsync(resourceTimeout);
                            if (!currentDatabase.Exists)
                            {
                                dbAbsent = true;
                                findings.Add(
                                    Finding(
                                        record,
                                        "database",
                                        "drop",
                                        "succeeded",
                                        "AlreadyAbsentAfterQueue"
                                    )
                                );
                                OwnedDatabaseDiagnostics.Record(
                                    "owned_database_cleanup",
                                    "database_revalidate_after_queue",
                                    "already_absent",
                                    revalidationTimer.Elapsed
                                );
                            }
                            else if (
                                record.DatabaseOid.HasValue
                                && currentDatabase.Oid == record.DatabaseOid
                                && currentDatabase.Comment == OwnedDatabaseLease.Marker(record)
                            )
                            {
                                OwnedDatabaseDiagnostics.Record(
                                    "owned_database_cleanup",
                                    "database_revalidate_after_queue",
                                    "succeeded",
                                    revalidationTimer.Elapsed
                                );
                                var dropTimer = Stopwatch.StartNew();
                                try
                                {
                                    using var dropTimeout = new CancellationTokenSource(
                                        databaseDropTimeout
                                    );
                                    await DropDatabaseWithCorrelationAsync(
                                        builder.ConnectionString,
                                        record.DatabaseName,
                                        dropTimeout.Token
                                    );
                                    findings.Add(
                                        Finding(
                                            record,
                                            "database",
                                            "drop",
                                            "succeeded",
                                            "OwnedResourceRemoved"
                                        )
                                    );
                                    dbAbsent = true;
                                    OwnedDatabaseDiagnostics.Record(
                                        "owned_database_cleanup",
                                        "database_drop_command",
                                        "succeeded",
                                        dropTimer.Elapsed
                                    );
                                }
                                catch (Exception ex)
                                {
                                    findings.Add(
                                        Finding(
                                            record,
                                            "database",
                                            "drop",
                                            "failed",
                                            Reason(ex),
                                            SqlState(ex)
                                        )
                                    );
                                    OwnedDatabaseDiagnostics.Record(
                                        "owned_database_cleanup",
                                        "database_drop_command",
                                        "failed",
                                        dropTimer.Elapsed,
                                        ex
                                    );
                                }
                            }
                            else
                            {
                                findings.Add(
                                    Finding(
                                        record,
                                        "database",
                                        "revalidate",
                                        "failed",
                                        "OwnershipMismatch"
                                    )
                                );
                                OwnedDatabaseDiagnostics.Record(
                                    "owned_database_cleanup",
                                    "database_revalidate_after_queue",
                                    "failed",
                                    revalidationTimer.Elapsed
                                );
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        findings.Add(
                            Finding(
                                record,
                                "database",
                                "revalidate",
                                "failed",
                                Reason(ex),
                                SqlState(ex)
                            )
                        );
                        OwnedDatabaseDiagnostics.Record(
                            "owned_database_cleanup",
                            "database_revalidate_after_queue",
                            "failed",
                            revalidationTimer.Elapsed,
                            ex
                        );
                    }
                }
                catch (Exception ex)
                {
                    findings.Add(
                        Finding(record, "database", "drop", "failed", Reason(ex), SqlState(ex))
                    );
                }
                finally
                {
                    if (gate is not null)
                    {
                        await gate.DisposeAsync();
                    }
                }
            }
            else if (dbAbsent)
            {
                findings.Add(Finding(record, "database", "drop", "succeeded", "AlreadyAbsent"));
            }

            if (roleVerified)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(resourceTimeout);
                    await using var connection = new NpgsqlConnection(builder.ConnectionString);
                    await connection.OpenAsync(timeout.Token).WaitAsync(resourceTimeout);
                    var currentServer = await OwnedDatabaseLease
                        .GetServerIdentityAsync(connection, timeout.Token)
                        .WaitAsync(resourceTimeout);
                    if (
                        !string.Equals(
                            currentServer,
                            record.ServerIdentity,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        findings.Add(
                            Finding(
                                record,
                                "role",
                                "revalidate",
                                "failed",
                                "ServerIdentityMismatch"
                            )
                        );
                        roleVerified = false;
                    }
                    var currentRole = roleVerified
                        ? await OwnedDatabaseLease
                            .GetRoleOwnershipAsync(connection, record.RoleName, timeout.Token)
                            .WaitAsync(resourceTimeout)
                        : default;
                    if (
                        roleVerified
                        && (
                            currentRole.Oid != record.RoleOid
                            || currentRole.Comment != OwnedDatabaseLease.Marker(record)
                        )
                    )
                    {
                        if (currentRole.Oid == 0)
                        {
                            findings.Add(
                                Finding(
                                    record,
                                    "role",
                                    "drop",
                                    "succeeded",
                                    "AlreadyAbsentAfterWait"
                                )
                            );
                            roleAbsent = true;
                        }
                        else
                        {
                            findings.Add(
                                Finding(record, "role", "revalidate", "failed", "OwnershipMismatch")
                            );
                        }

                        roleVerified = false;
                    }
                    if (roleVerified)
                    {
                        await OwnedDatabaseLease
                            .ExecuteAsync(
                                connection,
                                $"DROP ROLE {OwnedDatabaseLease.QuoteIdentifier(record.RoleName)}",
                                timeout.Token
                            )
                            .WaitAsync(resourceTimeout);
                        findings.Add(
                            Finding(record, "role", "drop", "succeeded", "OwnedResourceRemoved")
                        );
                        roleAbsent = true;
                    }
                }
                catch (Exception ex)
                {
                    findings.Add(
                        Finding(record, "role", "drop", "failed", Reason(ex), SqlState(ex))
                    );
                }
            }
            else if (roleAbsent)
            {
                findings.Add(Finding(record, "role", "drop", "succeeded", "AlreadyAbsent"));
            }

            if (dbAbsent && roleAbsent && !findings.Any(f => f.Outcome == "failed"))
            {
                OwnedDatabaseRegistry.Delete(record, registryDirectory);
            }

            return findings;
        }
        finally
        {
            if (leaseLock is not null)
            {
                OwnedDatabaseRegistry.ReleaseExclusiveLock(
                    leaseLock,
                    record.LeaseId,
                    registryDirectory
                );
            }
        }
    }

    private static async Task<(
        bool Exists,
        long Oid,
        string? Comment,
        long OwnerOid
    )> FindDatabaseAsync(NpgsqlConnection connection, string name, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT oid::bigint, shobj_description(oid, 'pg_database'), datdba::bigint FROM pg_database WHERE datname = @name",
            connection
        )
        {
            CommandTimeout = 5,
        };
        command.Parameters.AddWithValue("name", name);
        await using var reader = await command.ExecuteReaderAsync(ct).WaitAsync(resourceTimeout);
        return await reader.ReadAsync(ct)
            ? (
                true,
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetInt64(2)
            )
            : (false, 0, null, 0);
    }

    private static async Task DropDatabaseAsync(
        NpgsqlConnection connection,
        string name,
        CancellationToken cancellationToken
    )
    {
        await using var command = new NpgsqlCommand(
            $"DROP DATABASE {OwnedDatabaseLease.QuoteIdentifier(name)} WITH (FORCE)",
            connection
        )
        {
            CommandTimeout = (int)databaseDropTimeout.TotalSeconds,
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task DropDatabaseWithCorrelationAsync(
        string connectionString,
        string name,
        CancellationToken cancellationToken
    )
    {
        var connection = new NpgsqlConnection(connectionString);
        int? processId = null;
        string? backendStart = null;
        DateTimeOffset? commandStartedUtc = null;
        DateTimeOffset? commandCompletedUtc = null;
        var terminalState = "not_started";
        var disposalCompleted = false;

        try
        {
            await connection.OpenAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(5));
            processId = connection.ProcessID;
            commandStartedUtc = DateTimeOffset.UtcNow;
            terminalState = "running";
            var commandTask = DropDatabaseAsync(connection, name, cancellationToken);
            try
            {
                await commandTask.WaitAsync(databaseDropTimeout);
                terminalState =
                    commandTask.Status == TaskStatus.RanToCompletion
                        ? "succeeded"
                        : commandTask.Status.ToString();
            }
            catch
            {
                terminalState = commandTask.Status switch
                {
                    TaskStatus.Canceled => "canceled",
                    TaskStatus.Faulted => "faulted",
                    _ => "incomplete",
                };
                throw;
            }
            finally
            {
                commandCompletedUtc = DateTimeOffset.UtcNow;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            terminalState = "canceled";
            commandCompletedUtc ??= DateTimeOffset.UtcNow;
            throw;
        }
        catch
        {
            if (terminalState is "not_started" or "running")
            {
                terminalState = "faulted";
            }

            commandCompletedUtc ??= commandStartedUtc.HasValue ? DateTimeOffset.UtcNow : null;
            throw;
        }
        finally
        {
            try
            {
                await connection.DisposeAsync();
                disposalCompleted = true;
            }
            finally
            {
                OwnedDatabaseDiagnostics.RecordDropCommand(
                    processId,
                    backendStart,
                    terminalState,
                    commandStartedUtc,
                    commandCompletedUtc,
                    cancellationToken.IsCancellationRequested,
                    disposalCompleted
                );
            }
        }
    }

    private static bool ValidIdentity(OwnedDatabaseRecord record) =>
        Guid.TryParseExact(record.RunnerRunId, "N", out _)
        && Guid.TryParseExact(record.LeaseId, "N", out _)
        && record.DatabaseName == $"bbtest_{record.LeaseId}"
        && record.RoleName == $"bbrun_{record.LeaseId}"
        && !string.IsNullOrWhiteSpace(record.Nonce)
        && !string.IsNullOrWhiteSpace(record.ServerIdentity);

    private static CleanupFinding Finding(
        OwnedDatabaseRecord r,
        string resource,
        string action,
        string outcome,
        string reason,
        string? sqlState = null
    ) => new(r.RunnerRunId, r.LeaseId, resource, action, outcome, reason, sqlState);

    private static string Reason(Exception e) =>
        e switch
        {
            OwnedDatabaseMaintenanceGateTimeoutException => "MaintenanceGateQueueTimeout",
            TimeoutException => "CleanupTimeout",
            OperationCanceledException => "CleanupTimeout",
            PostgresException => "PostgresError",
            NpgsqlException => "ConnectionFailure",
            _ => "CleanupFailed",
        };

    private static string? SqlState(Exception e)
    {
        for (var current = e; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres.SqlState;
            }
        }

        return null;
    }

    private static bool IsSameProcessRunning(int processId, long expectedStartUtcTicks)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return OwnedDatabaseLease.GetProcessStartTicks(process) == expectedStartUtcTicks;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }
}
