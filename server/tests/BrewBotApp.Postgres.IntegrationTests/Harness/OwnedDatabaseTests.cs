using System.Diagnostics;
using BrewBotApp.TestSupport.Postgres;
using Npgsql;
using Xunit.Abstractions;

namespace BrewBotApp.Postgres.IntegrationTests.Harness;

public sealed class OwnedDatabaseTests
{
    private readonly ITestOutputHelper output;

    public OwnedDatabaseTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void Reports_dotnet_worker_processor_count()
    {
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    public async Task Lease_uses_unique_owned_database_and_restricted_runtime_role()
    {
        var settings = TestDatabaseSettings.Load();
        var runnerRunId = GetRunnerRunId();
        await using var first = await OwnedDatabaseLease.CreateAsync(settings, runnerRunId);
        await using var second = await OwnedDatabaseLease.CreateAsync(settings, runnerRunId);

        Assert.NotEqual(first.LeaseId, second.LeaseId);
        Assert.NotEqual(first.DatabaseName, second.DatabaseName);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(first.DatabaseName) <= 63);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(first.RoleName) <= 63);

        await using (var migration = await first.MigrationDataSource.OpenConnectionAsync())
        await using (
            var command = new NpgsqlCommand(
                "SELECT current_setting('server_version_num')::integer / 10000",
                migration
            )
        )
        {
            Assert.Equal(18, Convert.ToInt32(await command.ExecuteScalarAsync()));
        }

        await using (var runtime = await first.RuntimeDataSource.OpenConnectionAsync())
        await using (
            var command = new NpgsqlCommand(
                "SELECT current_database(), current_user, r.rolsuper, r.rolcreatedb, r.rolcreaterole, has_schema_privilege(current_user, 'public', 'CREATE') "
                    + ",(SELECT count(*) FROM pg_auth_members AS m WHERE m.member = r.oid) "
                    + "FROM pg_roles AS r WHERE r.rolname = current_user",
                runtime
            )
        )
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(first.DatabaseName, reader.GetString(0));
            Assert.Equal(first.RoleName, reader.GetString(1));
            Assert.False(reader.GetBoolean(2));
            Assert.False(reader.GetBoolean(3));
            Assert.False(reader.GetBoolean(4));
            Assert.False(reader.GetBoolean(5));
            Assert.Equal(0L, reader.GetInt64(6));
        }

        await using (var migration = await first.MigrationDataSource.OpenConnectionAsync())
        await using (
            var command = new NpgsqlCommand("SELECT current_database(), current_user", migration)
        )
        await using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(first.DatabaseName, reader.GetString(0));
            Assert.NotEqual(first.RoleName, reader.GetString(1));
        }

        await using (var runtime = await first.RuntimeDataSource.OpenConnectionAsync())
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand(
                    "CREATE SCHEMA must_be_denied",
                    runtime
                );
                await command.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", exception.SqlState);
        }

        var record = Assert.Single(
            OwnedDatabaseRegistry.LoadAll(),
            item => item.LeaseId == first.LeaseId
        );
        var mismatched = record with
        {
            DatabaseOid = record.DatabaseOid + 1,
            RoleOid = record.RoleOid + 1,
        };
        var mismatchFailure = await Assert.ThrowsAsync<AggregateException>(() =>
            OwnedDatabaseCleanup.CleanupAsync(
                settings,
                mismatched,
                allowCurrentWorker: true,
                lockAlreadyHeld: true
            )
        );
        Assert.Equal(2, mismatchFailure.InnerExceptions.Count);
        Assert.True(await DatabaseExistsAsync(settings, first.DatabaseName));
        Assert.True(await RoleExistsAsync(settings, first.RoleName));

        await using var siblingConnection = await second.RuntimeDataSource.OpenConnectionAsync();
        await first.DisposeAsync();
        Assert.False(await DatabaseExistsAsync(settings, first.DatabaseName));
        Assert.False(await RoleExistsAsync(settings, first.RoleName));
        Assert.True(await DatabaseExistsAsync(settings, second.DatabaseName));
        await using var siblingCommand = new NpgsqlCommand(
            "SELECT current_database(), current_user",
            siblingConnection
        );
        await using var siblingReader = await siblingCommand.ExecuteReaderAsync();
        Assert.True(await siblingReader.ReadAsync());
        Assert.Equal(second.DatabaseName, siblingReader.GetString(0));
        Assert.Equal(second.RoleName, siblingReader.GetString(1));
    }

    [Fact]
    public async Task Recovery_cleans_a_verified_lease_after_its_worker_process_is_killed()
    {
        var settings = TestDatabaseSettings.Load();
        var runnerRunId = GetRunnerRunId();
        var supportAssembly = typeof(OwnedDatabaseLease).Assembly.Location;
        using var child = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = Directory.GetCurrentDirectory(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        child.StartInfo.ArgumentList.Add(supportAssembly);
        child.StartInfo.ArgumentList.Add("hold-lease");
        child.StartInfo.Environment["BREWBOT_TEST_RUN_ID"] = runnerRunId;

        string? leaseId = null;
        string? databaseName = null;
        var started = false;
        try
        {
            started = child.Start();
            Assert.True(started);
            var output = child.StandardOutput.ReadLineAsync();
            var completed = await Task.WhenAny(output, Task.Delay(TimeSpan.FromSeconds(400)));
            Assert.Same(output, completed);
            var childInfo = (await output)?.Split('|');
            Assert.NotNull(childInfo);
            Assert.Equal(2, childInfo.Length);
            leaseId = childInfo[0];
            databaseName = childInfo[1];
            Assert.Contains(
                OwnedDatabaseRegistry.LoadAll(),
                item => item.LeaseId == leaseId && item.OwnerProcessId == child.Id
            );
        }
        finally
        {
            if (started)
            {
                await KillAndWaitAsync(child);
            }
        }

        await OwnedDatabaseCleanup.CleanupStaleAsync(settings);
        Assert.DoesNotContain(OwnedDatabaseRegistry.LoadAll(), item => item.LeaseId == leaseId);
        Assert.False(await DatabaseExistsAsync(settings, databaseName!));
        Assert.False(await RoleExistsAsync(settings, $"bbrun_{leaseId}"));
    }

    [Theory]
    [InlineData("IntentSaved")]
    [InlineData("RoleCommitted")]
    [InlineData("DatabaseCreated")]
    public async Task Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(
        string stage
    )
    {
        var settings = TestDatabaseSettings.Load();
        var runId = GetRunnerRunId();
        var supportAssembly = typeof(OwnedDatabaseLease).Assembly.Location;
        using var child = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = Directory.GetCurrentDirectory(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        child.StartInfo.ArgumentList.Add(supportAssembly);
        child.StartInfo.ArgumentList.Add("hold-allocation");
        child.StartInfo.ArgumentList.Add(stage);
        child.StartInfo.Environment["BREWBOT_TEST_RUN_ID"] = runId;
        var parentProcess = Process.GetCurrentProcess();
        child.StartInfo.Environment["BREWBOT_TEST_RUNNER_PID"] = parentProcess.Id.ToString(
            System.Globalization.CultureInfo.InvariantCulture
        );
        child.StartInfo.Environment["BREWBOT_TEST_RUNNER_START_UTC_TICKS"] = parentProcess
            .StartTime.ToUniversalTime()
            .Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var started = false;
        string[]? childInfo = null;
        try
        {
            started = child.Start();
            Assert.True(started);
            var readinessBudget =
                stage == OwnedDatabaseStages.DatabaseCreated
                    ? TimeSpan.FromSeconds(400)
                    : TimeSpan.FromSeconds(30);
            var readyLine = await child.StandardOutput.ReadLineAsync().WaitAsync(readinessBudget);
            Assert.NotNull(readyLine);
            childInfo = readyLine.Split('|');
            Assert.Equal(stage, childInfo[0]);
            Assert.Equal(4, childInfo.Length);
            var childRecord = Assert.Single(
                OwnedDatabaseRegistry.LoadAll(),
                item => item.LeaseId == childInfo[1]
            );
            Assert.Equal(child.Id, childRecord.OwnerProcessId);
            Assert.Equal(parentProcess.Id, childRecord.RunnerProcessId);
            Assert.Equal(
                parentProcess.StartTime.ToUniversalTime().Ticks,
                childRecord.RunnerProcessStartUtcTicks
            );
        }
        finally
        {
            if (started)
            {
                await KillAndWaitAsync(child);
            }
        }

        var leaseId = childInfo![1];
        var databaseName = childInfo[2];
        var roleName = childInfo[3];
        await OwnedDatabaseCleanup.CleanupStaleAsync(settings);
        Assert.DoesNotContain(OwnedDatabaseRegistry.LoadAll(), item => item.LeaseId == leaseId);
        Assert.False(await DatabaseExistsAsync(settings, databaseName));
        Assert.False(await RoleExistsAsync(settings, roleName));
    }

    [Fact]
    public async Task Cleanup_reports_corrupt_entry_and_still_cleans_valid_stale_sibling_and_skips_active_sibling()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = GetRunnerRunId();
        await using var stale = await OwnedDatabaseLease.CreateAsync(settings, runId);
        await using var active = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var tempDirectory = Path.Combine(
            Directory.GetCurrentDirectory(),
            ".artifacts",
            "cleanup-isolation",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var records = OwnedDatabaseRegistry.LoadAll();
            var staleRecord = Assert.Single(records, record => record.LeaseId == stale.LeaseId) with
            {
                OwnerProcessId = int.MaxValue,
                OwnerProcessStartUtcTicks = 1,
            };
            var activeRecord = Assert.Single(records, record => record.LeaseId == active.LeaseId);
            OwnedDatabaseRegistry.Save(staleRecord, tempDirectory);
            OwnedDatabaseRegistry.Save(activeRecord, tempDirectory);
            await File.WriteAllTextAsync(Path.Combine(tempDirectory, "corrupt.json"), "{");

            var report = await OwnedDatabaseCleanup.CleanupStaleAsync(settings, tempDirectory);
            Assert.Contains(
                report.Findings,
                finding =>
                    finding.Resource == "registry" && finding.ReasonCode == "RegistryInvalidJson"
            );
            Assert.Contains(
                report.Findings,
                finding =>
                    finding.LeaseId == stale.LeaseId
                    && finding.Resource == "database"
                    && finding.Outcome == "succeeded"
            );
            Assert.Contains(
                report.Findings,
                finding =>
                    finding.LeaseId == active.LeaseId && finding.ReasonCode == "WorkerStillActive"
            );
            Assert.False(await DatabaseExistsAsync(settings, stale.DatabaseName));
            Assert.True(await DatabaseExistsAsync(settings, active.DatabaseName));
            await using var activeConnection = await active.RuntimeDataSource.OpenConnectionAsync();
            await using var command = new NpgsqlCommand(
                "SELECT current_database()",
                activeConnection
            );
            Assert.Equal(active.DatabaseName, await command.ExecuteScalarAsync() as string);
            Assert.True(File.Exists(Path.Combine(tempDirectory, "corrupt.json")));
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Cleanup_cli_reports_independent_database_and_role_identity_failures()
    {
        var settings = TestDatabaseSettings.Load();
        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, GetRunnerRunId());
        var tempDirectory = Path.Combine(
            Directory.GetCurrentDirectory(),
            ".artifacts",
            "cleanup-isolation",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(tempDirectory);
        var reportPath = Path.Combine(tempDirectory, "report.json");
        try
        {
            var sourceRecord = Assert.Single(
                OwnedDatabaseRegistry.LoadAll(),
                item => item.LeaseId == lease.LeaseId
            );
            var record = sourceRecord with
            {
                DatabaseOid = sourceRecord.DatabaseOid + 1,
                RoleOid = sourceRecord.RoleOid + 1,
                OwnerProcessId = int.MaxValue,
                OwnerProcessStartUtcTicks = 1,
            };
            OwnedDatabaseRegistry.Save(record, tempDirectory);
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    WorkingDirectory = Directory.GetCurrentDirectory(),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            using (process)
            {
                process.StartInfo.ArgumentList.Add(typeof(OwnedDatabaseLease).Assembly.Location);
                process.StartInfo.ArgumentList.Add("cleanup");
                process.StartInfo.ArgumentList.Add("--report");
                process.StartInfo.ArgumentList.Add(reportPath);
                process.StartInfo.Environment["BREWBOT_TEST_OWNERSHIP_DIR"] = tempDirectory;
                try
                {
                    Assert.True(process.Start());
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
                    Assert.NotEqual(0, process.ExitCode);
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        await KillAndWaitAsync(process);
                    }
                }
            }
            using var reportJson = System.Text.Json.JsonDocument.Parse(
                await File.ReadAllTextAsync(reportPath)
            );
            var failures = reportJson
                .RootElement.GetProperty("Findings")
                .EnumerateArray()
                .Where(item => item.GetProperty("Outcome").GetString() == "failed")
                .ToArray();
            Assert.Contains(
                failures,
                item => item.GetProperty("Resource").GetString() == "database"
            );
            Assert.Contains(failures, item => item.GetProperty("Resource").GetString() == "role");
            Assert.All(
                failures,
                item => Assert.Equal(lease.LeaseId, item.GetProperty("LeaseId").GetString())
            );
            Assert.True(await DatabaseExistsAsync(settings, lease.DatabaseName));
            Assert.True(await RoleExistsAsync(settings, lease.RoleName));
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("placeholder")]
    public async Task Cleanup_cli_fails_closed_for_missing_or_malformed_configuration(
        string configCase
    )
    {
        var tempDirectory = Path.Combine(
            FindRepoRoot(),
            ".artifacts",
            "cleanup-config",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(tempDirectory);
        var envPath = Path.Combine(tempDirectory, "test.env");
        if (configCase == "malformed")
        {
            await File.WriteAllTextAsync(envPath, "BREWBOT_TEST_ADMIN_CONNECTION=\"invalid\n");
        }

        var reportPath = Path.Combine(tempDirectory, "report.json");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = Directory.GetCurrentDirectory(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.StartInfo.ArgumentList.Add(typeof(OwnedDatabaseLease).Assembly.Location);
        process.StartInfo.ArgumentList.Add("cleanup");
        process.StartInfo.ArgumentList.Add("--settings-probe");
        process.StartInfo.ArgumentList.Add(configCase);
        process.StartInfo.ArgumentList.Add("--report");
        process.StartInfo.ArgumentList.Add(reportPath);
        process.StartInfo.Environment["BREWBOT_TEST_ADMIN_CONNECTION"] =
            "Host=synthetic-user-value;Username=probe;Password=never-logged;Database=postgres";
        process.StartInfo.Environment["BREWBOT_TEST_ENV_FILE"] = envPath;
        process.StartInfo.Environment["BREWBOT_TEST_OWNERSHIP_DIR"] = tempDirectory;
        try
        {
            Assert.True(process.Start());
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.NotEqual(0, process.ExitCode);
            var output = await process.StandardOutput.ReadToEndAsync();
            Assert.DoesNotContain("never-logged", output, StringComparison.Ordinal);
            Assert.DoesNotContain(
                "REPLACE_WITH_PRIVATE_PLACEHOLDER",
                output,
                StringComparison.Ordinal
            );
            using var report = System.Text.Json.JsonDocument.Parse(
                await File.ReadAllTextAsync(reportPath)
            );
            Assert.Contains(
                report.RootElement.GetProperty("Findings").EnumerateArray(),
                item => item.GetProperty("ReasonCode").GetString() == "ConfigurationRejected"
            );
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Allocation_failure_preserves_primary_error_cleans_resources_and_releases_lease_lock()
    {
        var settings = TestDatabaseSettings.Load();
        var injected = new InvalidOperationException("injected allocation failure");
        string? leaseId = null;
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OwnedDatabaseLease.CreateWithStageObserverAsync(
                settings,
                GetRunnerRunId(),
                (stage, record) =>
                {
                    if (stage == OwnedDatabaseStages.DatabaseCreated)
                    {
                        leaseId = record.LeaseId;
                        throw injected;
                    }
                    return Task.CompletedTask;
                }
            )
        );

        Assert.Same(injected, actual);
        Assert.NotNull(leaseId);
        var releasedLock = OwnedDatabaseRegistry.AcquireExclusiveLock(leaseId!);
        OwnedDatabaseRegistry.ReleaseExclusiveLock(releasedLock, leaseId!);
        Assert.DoesNotContain(OwnedDatabaseRegistry.LoadAll(), item => item.LeaseId == leaseId);
        Assert.False(await DatabaseExistsAsync(settings, $"bbtest_{leaseId}"));
        Assert.False(await RoleExistsAsync(settings, $"bbrun_{leaseId}"));
    }

    [Fact]
    public async Task Cleanup_cli_settings_probe_accepts_a_synthetic_user_source_without_connecting()
    {
        var tempDirectory = Path.Combine(
            FindRepoRoot(),
            ".artifacts",
            "cleanup-config",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(tempDirectory);
        var reportPath = Path.Combine(tempDirectory, "user-report.json");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = FindRepoRoot(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.StartInfo.ArgumentList.Add(typeof(OwnedDatabaseLease).Assembly.Location);
        process.StartInfo.ArgumentList.Add("cleanup");
        process.StartInfo.ArgumentList.Add("--settings-probe");
        process.StartInfo.ArgumentList.Add("user");
        process.StartInfo.ArgumentList.Add("--report");
        process.StartInfo.ArgumentList.Add(reportPath);
        process.StartInfo.Environment["BREWBOT_TEST_OWNERSHIP_DIR"] = tempDirectory;
        try
        {
            Assert.True(process.Start());
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(0, process.ExitCode);
            using var report = System.Text.Json.JsonDocument.Parse(
                await File.ReadAllTextAsync(reportPath)
            );
            Assert.Contains(
                report.RootElement.GetProperty("Findings").EnumerateArray(),
                item => item.GetProperty("ReasonCode").GetString() == "SyntheticUserSourceAccepted"
            );
        }
        finally
        {
            if (!process.HasExited)
            {
                await KillAndWaitAsync(process);
            }

            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }

    private static string GetRunnerRunId()
    {
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        return Guid.TryParseExact(runId, "N", out _) ? runId! : Guid.NewGuid().ToString("N");
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (
                Directory.Exists(Path.Combine(current.FullName, "scripts"))
                && Directory.Exists(Path.Combine(current.FullName, "server"))
            )
            {
                return current.FullName;
            }

            current = current.Parent;
        }
        throw new InvalidOperationException("The repository root could not be located.");
    }

    private static async Task<bool> DatabaseExistsAsync(
        TestDatabaseSettings settings,
        string databaseName
    )
    {
        await using var connection = new NpgsqlConnection(settings.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)",
            connection
        );
        command.Parameters.AddWithValue("name", databaseName);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<bool> RoleExistsAsync(TestDatabaseSettings settings, string roleName)
    {
        await using var connection = new NpgsqlConnection(settings.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @name)",
            connection
        );
        command.Parameters.AddWithValue("name", roleName);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task KillAndWaitAsync(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await process.WaitForExitAsync(timeout.Token);
    }
}
