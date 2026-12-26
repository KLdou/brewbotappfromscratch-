using System.Diagnostics;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport;

internal static class Program
{
    internal static async Task<int> Main(string[] args)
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
            if (args.Length >= 1 && args[0] == "prepare-get-database")
            {
                return await PrepareGetDatabaseAsync(args);
            }
            if (args.Length >= 1 && args[0] == ActualResultGetCommands.PrepareCommand)
            {
                return await ActualResultGetCommands.RunPrepareAsync(args);
            }
            if (args.Length >= 1 && args[0] == ActualResultGetCommands.SelectCommand)
            {
                return await ActualResultGetCommands.RunSelectAsync(args);
            }
            if (args.Length >= 1 && args[0] == SessionAnalysisGetCommands.PrepareCommand)
            {
                return await SessionAnalysisGetCommands.RunPrepareAsync(args);
            }
            if (args.Length >= 1 && args[0] == "update-equipment-get-fixtures")
            {
                return await UpdateEquipmentGetFixturesAsync(args);
            }
            if (
                args.Length >= 1
                && (
                    args[0] == "update-brew-plan-get-fixtures"
                    || args[0] == "update-brew-plan-resources-get-fixtures"
                    || args[0] == "update-brew-session-detail-get-fixtures"
                    || args[0] == "update-brew-measurement-get-fixtures"
                    || args[0] == "update-inventory-history-get-fixtures"
                )
            )
            {
                return await RunBrewPlanMaintenanceAsync(
                    args,
                    BrewPlanReadFixtureUpdater.CreateForTransition
                );
            }
            if (
                args.Length >= 1
                && (args[0] == "generate-manifest" || args[0] == "--generate-manifest")
            )
            {
                string? targetPath = null;
                string? profileId = null;
                var targetProvided = false;
                for (var index = 1; index < args.Length; index++)
                {
                    if (args[index] == "--fixture-profile")
                    {
                        if (
                            profileId is not null
                            || index + 1 >= args.Length
                            || args[index + 1].StartsWith("--")
                        )
                        {
                            throw new InvalidOperationException(
                                "Manifest generator arguments are invalid."
                            );
                        }
                        profileId = args[++index];
                    }
                    else if (args[index].StartsWith("--") || targetProvided)
                    {
                        throw new InvalidOperationException(
                            "Manifest generator arguments are invalid."
                        );
                    }
                    else
                    {
                        targetPath = args[index];
                        targetProvided = true;
                    }
                }
                var profile = ReadFixtureProfiles.Resolve(profileId);
                var expectedFileName = ReadFixtureProfiles.GetManifestFileName(profile.Id);
                var targetFileName = targetPath is null ? null : Path.GetFileName(targetPath);
                if (
                    targetProvided
                    && profile.Id != ReadFixtureProfiles.BaselineId
                    && !string.Equals(targetFileName, expectedFileName, StringComparison.Ordinal)
                )
                {
                    throw new InvalidOperationException(
                        "Manifest target filename does not match the selected profile."
                    );
                }
                var effectiveTargetPath = targetPath is null
                    ? Path.GetFullPath(
                        Path.Combine(
                            AppContext.BaseDirectory,
                            "../../../Fixtures/Reads",
                            expectedFileName
                        )
                    )
                    : Path.GetFullPath(targetPath);
                var effectiveTargetFileName = Path.GetFileName(effectiveTargetPath);
                string[] protectedManifestFileNames =
                [
                    "read-fixtures.manifest.json",
                    "brew-plan-fixtures.manifest.json",
                    "equipment-fixtures.predecessor.manifest.json",
                    "brew-plan-fixtures.pre-resources.manifest.json",
                    "brew-plan-resources-fixtures.manifest.json",
                    "brew-plan-resources-fixtures.pre-session-detail.manifest.json",
                    "brew-session-detail-fixtures.manifest.json",
                    "brew-session-detail-fixtures.pre-measurement.manifest.json",
                    "brew-measurement-fixtures.manifest.json",
                    "brew-measurement-fixtures.pre-inventory-history.manifest.json",
                    "inventory-history-fixtures.manifest.json",
                    "actual-results-fixtures.manifest.json",
                    "session-analysis-fixtures.manifest.json",
                ];
                if (
                    targetProvided
                    && protectedManifestFileNames.Any(fileName =>
                        string.Equals(
                            effectiveTargetFileName,
                            fileName,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && !string.Equals(
                            effectiveTargetFileName,
                            expectedFileName,
                            StringComparison.Ordinal
                        )
                    )
                )
                {
                    throw new InvalidOperationException(
                        "Protected fixture manifest targets cannot be overwritten."
                    );
                }
                var manifest = ReadFixtureProfiles.GenerateExpectedManifest(profile.Id);
                if (
                    string.Equals(
                        profile.Id,
                        ReadFixtureProfiles.ActualResultsId,
                        StringComparison.Ordinal
                    )
                    || string.Equals(
                        profile.Id,
                        ReadFixtureProfiles.SessionAnalysisId,
                        StringComparison.Ordinal
                    )
                )
                {
                    File.WriteAllText(
                        effectiveTargetPath,
                        manifest.ToCrlfJson(),
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    );
                }
                else
                {
                    File.WriteAllText(effectiveTargetPath, manifest.ToJson());
                }
                Console.WriteLine($"Manifest generated: {effectiveTargetPath}");
                return 0;
            }
            Console.Error.WriteLine(
                "Usage: BrewBotApp.TestSupport.dll cleanup [--report path]|prepare-get-database --settings-file path [--refresh]|prepare-actual-results-get --env-file ./.env|prepare-session-analysis-get --env-file ./.env|select-actual-results-get activate|select-actual-results-get rollback|update-equipment-get-fixtures --settings-file path --env-file path --previous-manifest path --evidence-directory path [--registry-dir path] [--recover]|update-brew-plan-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]|update-brew-plan-resources-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]|update-brew-session-detail-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]|update-brew-measurement-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]|update-inventory-history-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]|hold-maintenance-gate identity|hold-lease|hold-allocation stage"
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

    private static async Task<int> PrepareGetDatabaseAsync(string[] args)
    {
        string? settingsFile = null;
        string? envFile = null;
        string? registryDir = null;
        var refresh = false;

        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--settings-file" && i + 1 < args.Length)
            {
                settingsFile = args[++i];
            }
            else if (args[i] == "--env-file" && i + 1 < args.Length)
            {
                envFile = args[++i];
            }
            else if (args[i] == "--registry-dir" && i + 1 < args.Length)
            {
                registryDir = args[++i];
            }
            else if (args[i] == "--refresh")
            {
                refresh = true;
            }
        }

        if (string.IsNullOrWhiteSpace(settingsFile))
        {
            Console.Error.WriteLine("Error: --settings-file is required for prepare-get-database.");
            return 2;
        }

        try
        {
            var adminSettings = TestDatabaseSettings.Load(envFile);
            var manifestPath = Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "read-fixtures.manifest.json"
            );
            var manifest = File.Exists(manifestPath)
                ? ReadDatabaseManifest.FromJson(File.ReadAllText(manifestPath))
                : ReadFixtureData.BuildExpectedManifest(
                    "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
                    ["20261007192548_InitialFullSchema"]
                );

            var provisioner = new ReadTestDatabaseProvisioner(
                adminSettings,
                manifest,
                settingsFile,
                registryDir
            );

            var identity = await provisioner.PrepareAsync(refresh);
            Console.WriteLine(
                $"Persistent GET database ready: {identity.DatabaseName} (generation: {identity.Generation}, reader: {identity.ReaderRoleName})"
            );
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"prepare-get-database failed: {ex}");
            return 1;
        }
    }

    private static async Task<int> UpdateEquipmentGetFixturesAsync(string[] args)
    {
        string? settingsFile = null;
        string? envFile = null;
        string? previousManifest = null;
        string? evidenceDir = null;
        string? registryDir = null;
        var recover = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 1; i < args.Length; i++)
        {
            var flag = args[i];
            if (!seen.Add(flag))
            {
                Console.Error.WriteLine($"Error: duplicate argument '{flag}'.");
                return 2;
            }

            switch (flag)
            {
                case "--settings-file":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                    {
                        Console.Error.WriteLine("Error: missing value for --settings-file.");
                        return 2;
                    }
                    settingsFile = args[++i];
                    break;
                case "--env-file":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                    {
                        Console.Error.WriteLine("Error: missing value for --env-file.");
                        return 2;
                    }
                    envFile = args[++i];
                    break;
                case "--previous-manifest":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                    {
                        Console.Error.WriteLine("Error: missing value for --previous-manifest.");
                        return 2;
                    }
                    previousManifest = args[++i];
                    break;
                case "--evidence-directory":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                    {
                        Console.Error.WriteLine("Error: missing value for --evidence-directory.");
                        return 2;
                    }
                    evidenceDir = args[++i];
                    break;
                case "--registry-dir":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                    {
                        Console.Error.WriteLine("Error: missing value for --registry-dir.");
                        return 2;
                    }
                    registryDir = args[++i];
                    break;
                case "--recover":
                    recover = true;
                    break;
                default:
                    Console.Error.WriteLine($"Error: unknown argument '{flag}'.");
                    return 2;
            }
        }

        if (
            string.IsNullOrWhiteSpace(settingsFile)
            || string.IsNullOrWhiteSpace(envFile)
            || string.IsNullOrWhiteSpace(previousManifest)
            || string.IsNullOrWhiteSpace(evidenceDir)
        )
        {
            Console.Error.WriteLine(
                "Error: --settings-file, --env-file, --previous-manifest, and --evidence-directory are required for update-equipment-get-fixtures."
            );
            return 2;
        }

        try
        {
            var options = new EquipmentFixtureUpdateOptions(
                EnvFile: envFile,
                SettingsFile: settingsFile,
                PreviousManifestPath: previousManifest,
                EvidenceDirectory: evidenceDir,
                RegistryDirectory: registryDir,
                Recover: recover
            );

            var metadataStore = new EquipmentFixtureMetadataStore();
            var updater = new EquipmentReadFixtureUpdater(metadataStore);
            var result = await updater.UpdateAsync(options);

            Console.WriteLine(
                $"Equipment GET fixtures updated: database={result.DatabaseName} generation={result.Generation} reader={result.ReaderRoleName} fixtureSha={result.NewFixtureSha256} equipment={result.EquipmentCount} power={result.PowerCount} device={result.DeviceCount} alreadyCurrent={result.AlreadyCurrent} recovered={result.Recovered}"
            );
            return 0;
        }
        catch (Exception ex)
        {
            var sanitizedMessage = SanitizeCliErrorMessage(ex);
            Console.Error.WriteLine(
                $"update-equipment-get-fixtures failed ({ex.GetType().Name}): {sanitizedMessage}"
            );
            return 1;
        }
    }

    internal static async Task<int> RunBrewPlanMaintenanceAsync(
        string[] args,
        Func<BrewPlanFixtureTransitionDefinition, IBrewPlanReadFixtureUpdater> createUpdater
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(createUpdater);

        BrewPlanFixtureTransitionDefinition? definition =
            args.Length >= 1
                ? args[0] switch
                {
                    "update-brew-plan-get-fixtures" => BrewPlanFixtureTransitionDefinition.Legacy,
                    "update-brew-plan-resources-get-fixtures" =>
                        BrewPlanFixtureTransitionDefinition.Resources,
                    "update-brew-session-detail-get-fixtures" =>
                        BrewPlanFixtureTransitionDefinition.SessionDetail,
                    "update-brew-measurement-get-fixtures" =>
                        BrewPlanFixtureTransitionDefinition.Measurement,
                    "update-inventory-history-get-fixtures" =>
                        BrewPlanFixtureTransitionDefinition.InventoryHistory,
                    _ => null,
                }
                : null;
        if (definition is null)
        {
            Console.Error.WriteLine("Invalid BrewPlan maintenance command.");
            return 2;
        }

        string? settingsFile = null;
        string? envFile = null;
        string? evidenceDirectory = null;
        string? registryDirectory = null;
        var recover = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 1; index < args.Length; index++)
        {
            var flag = args[index];
            if (!seen.Add(flag))
            {
                Console.Error.WriteLine("Invalid BrewPlan maintenance arguments.");
                return 2;
            }
            switch (flag)
            {
                case "--settings-file":
                case "--env-file":
                case "--evidence-directory":
                case "--registry-dir":
                    if (
                        index + 1 >= args.Length
                        || args[index + 1].StartsWith("--", StringComparison.Ordinal)
                        || string.IsNullOrWhiteSpace(args[index + 1])
                    )
                    {
                        Console.Error.WriteLine("Invalid BrewPlan maintenance arguments.");
                        return 2;
                    }
                    var value = args[++index];
                    if (flag == "--settings-file")
                    {
                        settingsFile = value;
                    }
                    else if (flag == "--env-file")
                    {
                        envFile = value;
                    }
                    else if (flag == "--evidence-directory")
                    {
                        evidenceDirectory = value;
                    }
                    else
                    {
                        registryDirectory = value;
                    }

                    break;
                case "--recover":
                    recover = true;
                    break;
                default:
                    Console.Error.WriteLine("Invalid BrewPlan maintenance arguments.");
                    return 2;
            }
        }
        if (
            string.IsNullOrWhiteSpace(settingsFile)
            || string.IsNullOrWhiteSpace(envFile)
            || string.IsNullOrWhiteSpace(evidenceDirectory)
        )
        {
            Console.Error.WriteLine("Required BrewPlan maintenance arguments are missing.");
            return 2;
        }
        try
        {
            var defaultRegistry = Path.GetFullPath(ReadDatabaseRegistry.DefaultRegistryDirectory);
            if (
                registryDirectory is not null
                && !string.Equals(
                    Path.GetFullPath(registryDirectory),
                    defaultRegistry,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Console.Error.WriteLine(
                    "BrewPlan maintenance failed (InvalidOperationException): Registry path is not the repository-owned default."
                );
                return 1;
            }
            var updater = createUpdater(definition);
            var result = await updater.UpdateAsync(
                new BrewPlanFixtureUpdateOptions(
                    settingsFile,
                    envFile,
                    evidenceDirectory,
                    defaultRegistry,
                    recover
                )
            );
            Console.WriteLine(
                $"BrewPlan GET fixture maintenance completed: database={result.DatabaseName} generation={result.Generation} reader={result.ReaderRoleName} fixtureSha={result.FixtureSha256} recovered={result.Recovered}"
            );
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(
                $"BrewPlan maintenance failed ({exception.GetType().Name}): Operation rejected or could not be completed; inspect protected local evidence."
            );
            return 1;
        }
    }

    private static string SanitizeCliErrorMessage(Exception ex)
    {
        var msg = ex.Message;
        if (
            msg.Contains("Password", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("Host=", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("User Id=", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("Username=", StringComparison.OrdinalIgnoreCase)
        )
        {
            return "Connection or configuration error (details redacted).";
        }
        return msg;
    }
}
