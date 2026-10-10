using System.Text.Json;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public static class OwnedDatabaseDiagnostics
{
    private static readonly object fileGate = new();

    public static void Record(
        string category,
        string stage,
        string outcome,
        TimeSpan elapsed,
        Exception? exception = null
    )
    {
        var directory = Environment.GetEnvironmentVariable("BREWBOT_TEST_SCHEMA_EVIDENCE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            var entry = new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                processId = Environment.ProcessId,
                category,
                stage,
                outcome,
                elapsedMilliseconds = Math.Round(elapsed.TotalMilliseconds, 1),
                exceptionType = exception?.GetType().Name,
                sqlState = FindSqlState(exception),
            };
            var path = Path.Combine(directory, $"provisioning-{Environment.ProcessId}.jsonl");
            lock (fileGate)
            {
                File.AppendAllText(path, JsonSerializer.Serialize(entry) + Environment.NewLine);
            }
        }
        catch (IOException)
        {
            // Diagnostics must never change the test's primary persistence result.
        }
        catch (Exception)
        {
            // Diagnostics must never change the test's primary persistence result.
        }
    }

    public static void RecordDropCommand(
        int? processId,
        string? backendStart,
        string terminalState,
        DateTimeOffset? commandStartedUtc,
        DateTimeOffset? commandCompletedUtc,
        bool cancellationRequested,
        bool connectionDisposalCompleted
    )
    {
        var directory = Environment.GetEnvironmentVariable("BREWBOT_TEST_SCHEMA_EVIDENCE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            var entry = new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                processId = Environment.ProcessId,
                category = "owned_database_cleanup",
                stage = "database_drop_correlation",
                commandCategory = "drop_database",
                outcome = terminalState,
                postgresProcessId = processId,
                postgresBackendStart = backendStart,
                commandStartedUtc,
                commandCompletedUtc,
                cancellationRequested,
                connectionDisposalCompleted,
            };
            var path = Path.Combine(directory, $"provisioning-{Environment.ProcessId}.jsonl");
            lock (fileGate)
            {
                File.AppendAllText(path, JsonSerializer.Serialize(entry) + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // Diagnostics must never change the test's primary persistence result.
        }
    }

    public static IReadOnlyList<object> SafeCleanupFindings(Exception exception)
    {
        IEnumerable<Exception> errors = exception is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions
            : new[] { exception };
        return errors
            .Select(error =>
            {
                if (error is CleanupFindingException structured)
                {
                    var finding = structured.Finding;
                    return (object)
                        new
                        {
                            resource = finding.Resource,
                            action = finding.Action,
                            reason = finding.ReasonCode,
                            sqlState = finding.SqlState,
                        };
                }

                return new
                {
                    resource = "unknown",
                    action = "cleanup",
                    reason = SafeExceptionKind(error),
                    sqlState = FindSqlState(error),
                };
            })
            .ToArray();
    }

    public static void AttachCleanupFindings(
        Exception primary,
        Exception cleanupFailure,
        string dataKey = "OwnedLeaseCleanupFindings"
    )
    {
        var findings = SafeCleanupFindings(cleanupFailure);
        if (findings.Count > 0)
        {
            primary.Data[dataKey] = JsonSerializer.Serialize(findings);
        }
    }

    private static string SafeExceptionKind(Exception? exception) =>
        exception switch
        {
            null => "None",
            TimeoutException => "Timeout",
            OperationCanceledException => "Cancelled",
            PostgresException => "PostgresError",
            NpgsqlException => "ConnectionFailure",
            _ => "CleanupFailed",
        };

    internal static string? FindSqlState(Exception? exception)
    {
        if (exception is null)
        {
            return null;
        }

        if (
            exception is CleanupFindingException structured
            && structured.Finding.SqlState is not null
        )
        {
            return structured.Finding.SqlState;
        }

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres.SqlState;
            }

            if (current is CleanupFindingException nested && nested.Finding.SqlState is not null)
            {
                return nested.Finding.SqlState;
            }
        }

        if (exception is AggregateException aggregate)
        {
            foreach (var inner in aggregate.Flatten().InnerExceptions)
            {
                if (inner is CleanupFindingException typed && typed.Finding.SqlState is not null)
                {
                    return typed.Finding.SqlState;
                }

                var nestedState = FindSqlState(inner);
                if (nestedState is not null)
                {
                    return nestedState;
                }
            }
        }

        return null;
    }
}
