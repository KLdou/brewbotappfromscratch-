using System.Diagnostics;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres;

namespace BrewBotApp.TestSupport;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "cleanup")
        {
            return await CleanupAsync(args);
        }

        try
        {
            if (args.Length == 2 && args[0] == "hold-maintenance-gate")
            {
                await using var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(args[1]);
                Console.WriteLine("gate-held");
                Console.Out.Flush();
                await Task.Delay(Timeout.InfiniteTimeSpan);
                return 0;
            }
            if (args.Length == 1 && args[0] == "hold-lease")
            {
                var settings = TestDatabaseSettings.Load();
                await using var lease = await OwnedDatabaseLease.CreateAsync(settings, GetRunId());
                Console.WriteLine($"{lease.LeaseId}|{lease.DatabaseName}");
                await Task.Delay(Timeout.InfiniteTimeSpan);
                return 0;
            }
            if (args.Length == 2 && args[0] == "hold-allocation")
            {
                var requested = args[1];
                var settings = TestDatabaseSettings.Load();
                await using var lease = await OwnedDatabaseLease.CreateWithStageObserverAsync(
                    settings,
                    GetRunId(),
                    (stage, record) =>
                    {
                        if (stage == requested)
                        {
                            Console.WriteLine(
                                $"{stage}|{record.LeaseId}|{record.DatabaseName}|{record.RoleName}"
                            );
                            Console.Out.Flush();
                            return Task.Delay(Timeout.InfiniteTimeSpan);
                        }
                        return Task.CompletedTask;
                    }
                );
                return 0;
            }
            Console.Error.WriteLine(
                "Usage: BrewBotApp.TestSupport.dll cleanup [--report path]|hold-maintenance-gate identity|hold-lease|hold-allocation stage"
            );
            return 2;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(
                $"PostgreSQL test-support command failed ({exception.GetType().Name})."
            );
            return 1;
        }
    }

    private static async Task<int> CleanupAsync(string[] args)
    {
        string? reportPath = null;
        var probe = args.Length == 5 && args[1] == "--settings-probe" ? args[2] : null;
        if (args.Length == 3 && args[1] == "--report")
        {
            reportPath = args[2];
        }
        else if (args.Length == 5 && args[1] == "--settings-probe" && args[3] == "--report")
        {
            reportPath = args[4];
        }
        else if (args.Length != 1)
        {
            Console.Error.WriteLine(
                "Usage: BrewBotApp.TestSupport.dll cleanup [--report path]|--settings-probe missing|malformed|user --report path"
            );
            return 2;
        }

        CleanupReport report;
        try
        {
            report = probe is null
                ? await OwnedDatabaseCleanup.CleanupStaleAsync(TestDatabaseSettings.Load())
                : ProbeSettings(probe, reportPath);
        }
        catch (Exception exception)
        {
            var finding = new CleanupFinding(
                "unknown",
                "unknown",
                "configuration",
                "load",
                "failed",
                exception is InvalidOperationException ? "ConfigurationRejected" : "CleanupFailed"
            );
            report = new CleanupReport([finding]);
        }

        var destination =
            reportPath
            ?? Path.Combine(
                Directory.GetCurrentDirectory(),
                ".artifacts",
                "postgres-cleanup",
                $"cleanup-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}.json"
            );
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
            await File.WriteAllTextAsync(
                destination,
                JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })
            );
        }
        catch
        {
            Console.Error.WriteLine("Cleanup report could not be persisted.");
            return 1;
        }
        foreach (var finding in report.Findings)
        {
            Console.WriteLine(
                $"runner={finding.RunnerRunId} lease={finding.LeaseId} resource={finding.Resource} action={finding.Action} outcome={finding.Outcome} reason={finding.ReasonCode} sqlstate={finding.SqlState ?? "none"}"
            );
        }
        return report.HasFailures ? 1 : 0;
    }

    private static CleanupReport ProbeSettings(string probe, string? reportPath)
    {
        try
        {
            switch (probe)
            {
                case "missing":
                    _ = TestDatabaseSettings.FromSources(null, null, null);
                    return new CleanupReport([
                        new(
                            "unknown",
                            "unknown",
                            "configuration",
                            "probe",
                            "failed",
                            "UnexpectedConfigurationAccepted"
                        ),
                    ]);
                case "malformed":
                    if (string.IsNullOrWhiteSpace(reportPath))
                    {
                        throw new InvalidOperationException("Probe report path is required.");
                    }

                    var malformedPath = Path.Combine(
                        Path.GetDirectoryName(Path.GetFullPath(reportPath))!,
                        "malformed-config.env"
                    );
                    File.WriteAllText(malformedPath, "BREWBOT_TEST_ADMIN_CONNECTION=\"invalid\n");
                    try
                    {
                        _ = TestDatabaseSettings.FromSources(null, null, malformedPath);
                    }
                    finally
                    {
                        File.Delete(malformedPath);
                    }
                    return new CleanupReport([
                        new(
                            "unknown",
                            "unknown",
                            "configuration",
                            "probe",
                            "failed",
                            "UnexpectedConfigurationAccepted"
                        ),
                    ]);
                case "placeholder":
                    _ = TestDatabaseSettings.FromSources(
                        "Host=synthetic;Username=probe;Password=REPLACE_WITH_PRIVATE_PLACEHOLDER;Database=postgres",
                        null,
                        null
                    );
                    return new CleanupReport([
                        new(
                            "unknown",
                            "unknown",
                            "configuration",
                            "probe",
                            "failed",
                            "UnexpectedConfigurationAccepted"
                        ),
                    ]);
                case "user":
                    _ = TestDatabaseSettings.FromSources(
                        null,
                        "Host=user-probe;Username=probe;Password=synthetic;Database=postgres",
                        null
                    );
                    return new CleanupReport([
                        new(
                            "unknown",
                            "unknown",
                            "configuration",
                            "probe",
                            "succeeded",
                            "SyntheticUserSourceAccepted"
                        ),
                    ]);
                default:
                    return new CleanupReport([
                        new(
                            "unknown",
                            "unknown",
                            "configuration",
                            "probe",
                            "failed",
                            "UnknownProbe"
                        ),
                    ]);
            }
        }
        catch (InvalidOperationException)
        {
            return new CleanupReport([
                new(
                    "unknown",
                    "unknown",
                    "configuration",
                    "probe",
                    "failed",
                    "ConfigurationRejected"
                ),
            ]);
        }
    }

    private static string GetRunId()
    {
        var value = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        return Guid.TryParseExact(value, "N", out _) ? value! : Guid.NewGuid().ToString("N");
    }
}
