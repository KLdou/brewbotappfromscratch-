using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Schema;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ReadTestDatabaseProvisioner : IReadTestDatabaseProvisioner
{
    private static readonly Regex databaseNameRegex = new(
        "^[a-z0-9_]{1,63}$",
        RegexOptions.Compiled
    );
    private static readonly Regex roleNameRegex = new("^[a-z0-9_]{1,63}$", RegexOptions.Compiled);

    private readonly TestDatabaseSettings adminSettings;
    private readonly ReadDatabaseManifest expectedManifest;
    private readonly string settingsFilePath;
    private readonly string registryDirectory;
    private readonly string fixtureProfileId;
    private readonly Func<BrewBotDbContext, NpgsqlConnection, CancellationToken, Task>? seedAction;
    private readonly string? expectedServerIdentity;
    private readonly bool skipBroadRecovery;
    private readonly bool acquireLifecycleLock;
    private readonly Action<ReadDatabaseRegistryEntry>? onReadyBeforePublish;

    public ReadTestDatabaseProvisioner(
        TestDatabaseSettings adminSettings,
        ReadDatabaseManifest expectedManifest,
        string settingsFilePath,
        string? registryDirectory = null
    )
        : this(
            adminSettings,
            expectedManifest,
            settingsFilePath,
            registryDirectory,
            fixtureProfileId: null,
            seedAction: null,
            expectedServerIdentity: null,
            skipBroadRecovery: false,
            acquireLifecycleLock: true,
            onReadyBeforePublish: null
        ) { }

    internal ReadTestDatabaseProvisioner(
        TestDatabaseSettings adminSettings,
        ReadDatabaseManifest expectedManifest,
        string settingsFilePath,
        string? registryDirectory,
        string? fixtureProfileId,
        Func<BrewBotDbContext, NpgsqlConnection, CancellationToken, Task>? seedAction,
        string? expectedServerIdentity,
        bool skipBroadRecovery,
        bool acquireLifecycleLock,
        Action<ReadDatabaseRegistryEntry>? onReadyBeforePublish = null
    )
    {
        this.adminSettings =
            adminSettings ?? throw new ArgumentNullException(nameof(adminSettings));
        this.expectedManifest =
            expectedManifest ?? throw new ArgumentNullException(nameof(expectedManifest));
        this.settingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? throw new ArgumentException(
                "Settings file path is required.",
                nameof(settingsFilePath)
            )
            : Path.GetFullPath(settingsFilePath);
        this.registryDirectory = string.IsNullOrWhiteSpace(registryDirectory)
            ? ReadDatabaseRegistry.DefaultRegistryDirectory
            : Path.GetFullPath(registryDirectory);
        this.fixtureProfileId = ReadFixtureProfiles.Resolve(fixtureProfileId).Id;
        this.seedAction = seedAction;
        this.expectedServerIdentity = expectedServerIdentity;
        this.skipBroadRecovery = skipBroadRecovery;
        this.acquireLifecycleLock = acquireLifecycleLock;
        this.onReadyBeforePublish = onReadyBeforePublish;
    }

    public async Task<ReadDatabaseIdentity> PrepareAsync(
        bool refresh,
        CancellationToken cancellationToken = default
    )
    {
        // 1. Cross-process lifecycle lock
        ReadSettingsPublisher.ValidateRegistryDirectory(this.registryDirectory, FindRepoRoot());
        ReadSettingsPublisher.ValidateTargetFilePath(this.settingsFilePath, FindRepoRoot());
        await using var lifecycleLock = this.acquireLifecycleLock
            ? await ReadLifecycleLock.AcquireAsync(
                this.registryDirectory,
                cancellationToken: cancellationToken
            )
            : null;

        // 2. Pre-validate target settings path within repository root
        // 3. Recover unfinished (non-Ready) stages unless isolated profile mode forbids broad cleanup
        if (!this.skipBroadRecovery)
        {
            await this.RecoverUnfinishedStagesAsync(cancellationToken);
        }

        // 4. If not refreshing, reuse existing valid ready database or fail closed
        if (!refresh)
        {
            var latestReady = ReadDatabaseRegistry.GetLatestReady(this.registryDirectory);
            if (latestReady is null)
            {
                throw new InvalidOperationException(
                    "No ready persistent GET database generation was found in the registry. Run with -Refresh to provision a new generation."
                );
            }

            if (
                !string.Equals(
                    latestReady.SchemaSha256,
                    this.expectedManifest.SchemaSha256,
                    StringComparison.OrdinalIgnoreCase
                )
                || !string.Equals(
                    latestReady.FixtureSha256,
                    this.expectedManifest.FixtureSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"The ready persistent GET database generation '{latestReady.Generation}' has drifted from the expected manifest (schema or fixture hash mismatch). Run with -Refresh to provision a new generation."
                );
            }

            if (!File.Exists(this.settingsFilePath))
            {
                throw new InvalidOperationException(
                    $"Settings file '{this.settingsFilePath}' does not exist. Run with -Refresh to provision and publish a generation."
                );
            }

            var loaded = ReadTestDatabaseSettings.Load(this.settingsFilePath);
            if (
                !string.Equals(
                    loaded.Generation,
                    latestReady.Generation,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"Settings file specifies generation '{loaded.Generation}', but registry ready generation is '{latestReady.Generation}'. Run with -Refresh to synchronize."
                );
            }

            await using var readDb = new ReadTestDatabase(loaded, this.expectedManifest);
            return await readDb.ValidateAsync(cancellationToken);
        }

        // 5. Explicit refresh: provision a new generation
        return await this.ProvisionNewGenerationAsync(cancellationToken);
    }

    private async Task<ReadDatabaseIdentity> ProvisionNewGenerationAsync(
        CancellationToken cancellationToken
    )
    {
        var generation = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var database = $"bbget_{generation}";
        var role = $"bbgetr_{generation}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var marker = $"BrewBotAppRead:v1:{generation}:{nonce}";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        var adminBuilder = new NpgsqlConnectionStringBuilder(
            this.adminSettings.AdminConnectionString
        )
        {
            Timeout = 10,
            CommandTimeout = 10,
        };

        await using var adminConnection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync(cancellationToken);

        var serverIdentity = await OwnedDatabaseLease.GetServerIdentityAsync(
            adminConnection,
            cancellationToken
        );

        if (
            !string.IsNullOrWhiteSpace(this.expectedServerIdentity)
            && !string.Equals(serverIdentity, this.expectedServerIdentity, StringComparison.Ordinal)
        )
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "verify-admin-server",
                "AdminServerIdentityMismatch"
            );
        }

        var record = new ReadDatabaseRegistryEntry(
            generation,
            database,
            0,
            role,
            0,
            serverIdentity,
            nonce,
            "IntentSaved",
            this.expectedManifest.SchemaSha256,
            this.expectedManifest.FixtureSha256,
            DateTimeOffset.UtcNow
        );
        ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

        try
        {
            // 1. Create reader role
            await ExecuteAsync(
                adminConnection,
                $"CREATE ROLE \"{role}\" NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS NOLOGIN",
                cancellationToken
            );
            await ExecuteAsync(
                adminConnection,
                $"COMMENT ON ROLE \"{role}\" IS '{marker}'",
                cancellationToken
            );

            var roleOid = (uint)
                await ScalarLongAsync(
                    adminConnection,
                    "SELECT oid::bigint FROM pg_roles WHERE rolname = @name",
                    role,
                    cancellationToken
                );

            record = record with { ReaderRoleOid = roleOid, Stage = "RoleCommitted" };
            ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

            // 2. Create database owned by creator (not reader!)
            await using (
                var gate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                    serverIdentity,
                    cancellationToken
                )
            )
            {
                await ExecuteAsync(
                    adminConnection,
                    $"CREATE DATABASE \"{database}\"",
                    cancellationToken,
                    commandTimeoutSeconds: 60
                );
            }

            var databaseOid = (uint)
                await ScalarLongAsync(
                    adminConnection,
                    "SELECT oid::bigint FROM pg_database WHERE datname = @name",
                    database,
                    cancellationToken
                );

            await ExecuteAsync(
                adminConnection,
                $"COMMENT ON DATABASE \"{database}\" IS '{marker}'",
                cancellationToken
            );

            record = record with { DatabaseOid = databaseOid, Stage = "DatabaseCreated" };
            ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

            // 3. Revoke public connect, grant role connect
            await ExecuteAsync(
                adminConnection,
                $"REVOKE ALL ON DATABASE \"{database}\" FROM PUBLIC",
                cancellationToken
            );
            await ExecuteAsync(
                adminConnection,
                $"GRANT CONNECT ON DATABASE \"{database}\" TO \"{role}\"",
                cancellationToken
            );

            // 4. Connect to target database as admin for migration and seeding
            var dbAdminBuilder = new NpgsqlConnectionStringBuilder(adminBuilder.ConnectionString)
            {
                Database = database,
            };

            await using (var dbAdmin = new NpgsqlConnection(dbAdminBuilder.ConnectionString))
            {
                await dbAdmin.OpenAsync(cancellationToken);

                // Migration
                var migSw = Stopwatch.StartNew();
                await using var migSource = NpgsqlDataSource.Create(
                    dbAdminBuilder.ConnectionString
                );
                var options = new DbContextOptionsBuilder<BrewBotDbContext>()
                    .UseNpgsql(
                        migSource,
                        npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
                    )
                    .Options;

                await using (var context = new BrewBotDbContext(options))
                {
                    var assemblyMigrations = context
                        .Database.GetMigrations()
                        .OrderBy(value => value, StringComparer.Ordinal)
                        .ToArray();
                    var expectedMigrations = this
                        .expectedManifest.Migrations.OrderBy(value => value, StringComparer.Ordinal)
                        .ToArray();
                    if (
                        this.seedAction is not null
                        && !assemblyMigrations.SequenceEqual(
                            expectedMigrations,
                            StringComparer.Ordinal
                        )
                    )
                    {
                        throw new ActualResultGetOperationException(
                            ActualResultGetCommands.PrepareCommand,
                            "verify-migrations",
                            "AssemblyMigrationMismatch"
                        );
                    }

                    await context.Database.MigrateAsync(cancellationToken);

                    if (this.seedAction is not null)
                    {
                        var appliedMigrations = (
                            await context.Database.GetAppliedMigrationsAsync(cancellationToken)
                        )
                            .OrderBy(value => value, StringComparer.Ordinal)
                            .ToArray();
                        if (
                            !appliedMigrations.SequenceEqual(
                                expectedMigrations,
                                StringComparer.Ordinal
                            )
                        )
                        {
                            throw new ActualResultGetOperationException(
                                ActualResultGetCommands.PrepareCommand,
                                "verify-migrations",
                                "AppliedMigrationMismatch"
                            );
                        }
                    }
                }
                migSw.Stop();
                Console.WriteLine(
                    $"[provision] Migration completed in {migSw.ElapsedMilliseconds}ms"
                );

                record = record with { Stage = "Migrated" };
                ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

                // Seeding
                var seedSw = Stopwatch.StartNew();
                await using (var context = new BrewBotDbContext(options))
                {
                    if (this.seedAction is not null)
                    {
                        await this.seedAction(context, dbAdmin, cancellationToken);
                    }
                    else
                    {
                        await ReadFixtureData.SeedAsync(context, cancellationToken);
                    }
                }
                seedSw.Stop();
                Console.WriteLine(
                    $"[provision] Seeding completed in {seedSw.ElapsedMilliseconds}ms"
                );

                record = record with { Stage = "Seeded" };
                ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

                // 5. Table-by-table explicit ACL configuration (NO default privileges, NO sequences)
                var aclSw = Stopwatch.StartNew();
                await ExecuteAsync(
                    dbAdmin,
                    "REVOKE CREATE ON SCHEMA public FROM PUBLIC",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    "REVOKE ALL ON SCHEMA public FROM PUBLIC",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    "REVOKE ALL ON SCHEMA brew FROM PUBLIC",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    "DO $$ DECLARE schema_name text; BEGIN FOR schema_name IN SELECT nspname FROM pg_namespace WHERE nspname NOT IN ('information_schema') AND nspname NOT LIKE 'pg_%' LOOP EXECUTE format('REVOKE ALL ON SCHEMA %I FROM PUBLIC', schema_name); EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA %I FROM PUBLIC', schema_name); EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA %I FROM PUBLIC', schema_name); EXECUTE format('REVOKE ALL ON ALL FUNCTIONS IN SCHEMA %I FROM PUBLIC', schema_name); END LOOP; END $$",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    $"GRANT USAGE ON SCHEMA public TO \"{role}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    $"GRANT USAGE ON SCHEMA brew TO \"{role}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    dbAdmin,
                    $"GRANT SELECT ON \"public\".\"__EFMigrationsHistory\" TO \"{role}\"",
                    cancellationToken
                );

                foreach (var table in this.expectedManifest.Tables)
                {
                    await ExecuteAsync(
                        dbAdmin,
                        $"GRANT SELECT ON \"brew\".\"{table.TableName}\" TO \"{role}\"",
                        cancellationToken
                    );
                }

                await ExecuteAsync(
                    dbAdmin,
                    $"GRANT EXECUTE ON FUNCTION pg_control_system() TO \"{role}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    adminConnection,
                    $"ALTER ROLE \"{role}\" SET default_transaction_read_only = on",
                    cancellationToken
                );
                await ExecuteAsync(
                    adminConnection,
                    $"ALTER ROLE \"{role}\" LOGIN NOINHERIT PASSWORD '{password}'",
                    cancellationToken
                );
                aclSw.Stop();
                Console.WriteLine($"[provision] ACL configured in {aclSw.ElapsedMilliseconds}ms");

                record = record with { Stage = "AclConfigured" };
                ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);
            }

            // 6. Preflight validation with Reader Role via ReadTestDatabase
            var readerBuilder = new NpgsqlConnectionStringBuilder(adminBuilder.ConnectionString)
            {
                Database = database,
                Username = role,
                Password = password,
                Pooling = false,
            };

            var readerSettings = ReadTestDatabaseSettings.Create(
                readerBuilder.ConnectionString,
                generation,
                databaseOid,
                roleOid,
                serverIdentity,
                nonce,
                this.fixtureProfileId
            );

            await using var preflightDb = new ReadTestDatabase(
                readerSettings,
                this.expectedManifest
            );
            var preflightSw = Stopwatch.StartNew();
            var verifiedIdentity = await preflightDb.ValidateAsync(cancellationToken);
            preflightSw.Stop();
            Console.WriteLine(
                $"[provision] Reader preflight completed in {preflightSw.ElapsedMilliseconds}ms"
            );

            // 7. Record recovery marker BEFORE marking Ready so interruption before publish cannot lose linkage
            record = record with
            {
                Stage = "Ready",
            };
            this.onReadyBeforePublish?.Invoke(record);
            ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);

            // 8. Publish settings file atomically via ReadSettingsPublisher
            await ReadSettingsPublisher.PublishAsync(
                this.settingsFilePath,
                readerBuilder.ConnectionString,
                generation,
                databaseOid,
                roleOid,
                serverIdentity,
                nonce,
                cancellationToken,
                this.fixtureProfileId,
                requireAbsent: this.skipBroadRecovery
            );

            return verifiedIdentity;
        }
        catch (Exception provisioningError)
        {
            var cleanupOutcome = await ReadCleanupCoordinator.HandleProvisioningFailureAsync(
                record,
                () =>
                    TryCleanupGenerationAsync(
                        adminConnection,
                        serverIdentity,
                        database,
                        role,
                        marker,
                        record.DatabaseOid,
                        record.ReaderRoleOid,
                        CancellationToken.None
                    )
            );
            // A Ready generation is retained even when publishing reader settings failed.
            if (!string.Equals(record.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
            {
                if (cleanupOutcome.Completed)
                {
                    record = record with
                    {
                        Stage = "Failed",
                        CleanedUpAtUtc = DateTimeOffset.UtcNow,
                    };
                    ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record);
                }
                else
                {
                    throw new AggregateException(
                        "Provisioning failed and ownership-verified cleanup retained at least one ambiguous resource: "
                            + cleanupOutcome.DatabaseResult
                            + "; "
                            + cleanupOutcome.RoleResult,
                        provisioningError
                    );
                }
            }
            throw;
        }
    }

    private async Task RecoverUnfinishedStagesAsync(CancellationToken cancellationToken)
    {
        var entries = ReadDatabaseRegistry.LoadEntries(this.registryDirectory);
        var unfinished = entries
            .Where(e =>
                !string.Equals(e.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(e.Stage, "CleanedUp", StringComparison.OrdinalIgnoreCase)
            )
            .ToList();

        if (unfinished.Count == 0)
        {
            return;
        }

        var adminBuilder = new NpgsqlConnectionStringBuilder(
            this.adminSettings.AdminConnectionString
        )
        {
            Timeout = 10,
            CommandTimeout = 10,
        };

        await using var adminConnection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync(cancellationToken);

        var currentServerIdentity = await OwnedDatabaseLease.GetServerIdentityAsync(
            adminConnection,
            cancellationToken
        );

        var cleanupFailures = new List<string>();
        foreach (var entry in unfinished)
        {
            // Verify server identity matches
            if (
                string.IsNullOrWhiteSpace(entry.ServerIdentity)
                || !string.Equals(
                    entry.ServerIdentity,
                    currentServerIdentity,
                    StringComparison.Ordinal
                )
            )
            {
                cleanupFailures.Add(
                    $"Generation {entry.Generation}: independent server identity mismatch; retained resources."
                );
                continue;
            }

            // Verify database name and role name format and length <= 63 bytes
            if (
                !databaseNameRegex.IsMatch(entry.DatabaseName)
                || !roleNameRegex.IsMatch(entry.ReaderRoleName)
                || System.Text.Encoding.UTF8.GetByteCount(entry.DatabaseName) > 63
                || System.Text.Encoding.UTF8.GetByteCount(entry.ReaderRoleName) > 63
            )
            {
                cleanupFailures.Add(
                    $"Generation {entry.Generation}: malformed generated names; retained resources."
                );
                continue;
            }

            var marker = $"BrewBotAppRead:v1:{entry.Generation}:{entry.OwnershipNonce}";
            var outcome = await TryCleanupGenerationAsync(
                adminConnection,
                currentServerIdentity,
                entry.DatabaseName,
                entry.ReaderRoleName,
                marker,
                entry.DatabaseOid,
                entry.ReaderRoleOid,
                cancellationToken
            );

            if (outcome.Completed)
            {
                var updated = entry with
                {
                    Stage = "CleanedUp",
                    CleanedUpAtUtc = DateTimeOffset.UtcNow,
                };
                ReadDatabaseRegistry.SaveEntry(this.registryDirectory, updated);
            }
            else
            {
                cleanupFailures.Add(
                    $"Generation {entry.Generation}: {outcome.DatabaseResult}; {outcome.RoleResult}"
                );
            }
        }
        if (cleanupFailures.Count > 0)
        {
            throw new InvalidOperationException(
                "Persistent GET recovery retained resources: " + string.Join(" | ", cleanupFailures)
            );
        }
    }

    private static async Task<ReadCleanupOutcome> TryCleanupGenerationAsync(
        NpgsqlConnection adminConnection,
        string serverIdentity,
        string database,
        string role,
        string marker,
        uint expectedDbOid,
        uint expectedRoleOid,
        CancellationToken ct
    )
    {
        using var identityTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var liveServer = await OwnedDatabaseLease.GetServerIdentityAsync(
            adminConnection,
            identityTimeout.Token
        );
        if (!string.Equals(liveServer, serverIdentity, StringComparison.Ordinal))
        {
            return new ReadCleanupOutcome(
                false,
                "database: server mismatch; retained",
                "role: server mismatch; retained"
            );
        }

        return await ReadCleanupCoordinator.ExecuteAsync(
            async cleanupToken =>
            {
                var databaseIdentity = await GetDatabaseIdentityAsync(
                    adminConnection,
                    database,
                    cleanupToken
                );
                var decision = ReadCleanupCoordinator.EvaluateIdentity(
                    databaseIdentity,
                    expectedDbOid,
                    marker
                );
                if (!decision.IsAbsent)
                {
                    if (!decision.IsOwned)
                    {
                        return "database: ownership marker/OID missing or mismatched; retained";
                    }
                    await ExecuteAsync(
                        adminConnection,
                        "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()",
                        cleanupToken,
                        parameterName: "name",
                        parameterValue: database
                    );
                    await ExecuteAsync(
                        adminConnection,
                        $"DROP DATABASE \"{database}\"",
                        cleanupToken
                    );
                    return "database: dropped after identity verification";
                }
                return "database: absent";
            },
            async cleanupToken =>
            {
                var roleIdentity = await GetRoleIdentityAsync(adminConnection, role, cleanupToken);
                var decision = ReadCleanupCoordinator.EvaluateIdentity(
                    roleIdentity,
                    expectedRoleOid,
                    marker
                );
                if (!decision.IsAbsent)
                {
                    if (!decision.IsOwned)
                    {
                        return "role: ownership marker/OID missing or mismatched; retained";
                    }
                    await ExecuteAsync(adminConnection, $"DROP ROLE \"{role}\"", cleanupToken);
                    return "role: dropped after identity verification";
                }
                return "role: absent";
            }
        );
    }

    private static async Task<ReadOwnedResourceIdentity> GetDatabaseIdentityAsync(
        NpgsqlConnection conn,
        string dbName,
        CancellationToken ct
    )
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT oid, shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @name",
            conn
        );
        cmd.Parameters.AddWithValue("name", dbName);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return new ReadOwnedResourceIdentity(false, 0, null);
        }
        return new ReadOwnedResourceIdentity(
            true,
            Convert.ToUInt32(reader.GetValue(0)),
            reader.IsDBNull(1) ? null : reader.GetString(1)
        );
    }

    private static async Task<ReadOwnedResourceIdentity> GetRoleIdentityAsync(
        NpgsqlConnection conn,
        string roleName,
        CancellationToken ct
    )
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT oid, shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name",
            conn
        );
        cmd.Parameters.AddWithValue("name", roleName);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return new ReadOwnedResourceIdentity(false, 0, null);
        }
        return new ReadOwnedResourceIdentity(
            true,
            Convert.ToUInt32(reader.GetValue(0)),
            reader.IsDBNull(1) ? null : reader.GetString(1)
        );
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        CancellationToken ct,
        string? parameterName = null,
        object? parameterValue = null,
        int commandTimeoutSeconds = 10
    )
    {
        await using var command = new NpgsqlCommand(sql, connection)
        {
            CommandTimeout = commandTimeoutSeconds,
        };
        if (!string.IsNullOrEmpty(parameterName) && parameterValue is not null)
        {
            command.Parameters.AddWithValue(parameterName, parameterValue);
        }

        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<long> ScalarLongAsync(
        NpgsqlConnection connection,
        string sql,
        string name,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("name", name);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (
                Directory.Exists(Path.Combine(current.FullName, ".git"))
                || File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx"))
            )
            {
                return current.FullName;
            }
            current = current.Parent;
        }

        return Directory.GetCurrentDirectory();
    }
}
