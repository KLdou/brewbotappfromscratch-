using System.Data;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Schema;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewPlanReadFixtureUpdater : IBrewPlanReadFixtureUpdater
{
    private readonly IBrewPlanFixtureRecoveryStore recoveryStore;
    private readonly IBrewPlanFixtureBatchFactory batchFactory;

    public BrewPlanReadFixtureUpdater(
        IBrewPlanFixtureRecoveryStore recoveryStore,
        IBrewPlanFixtureBatchFactory batchFactory
    )
    {
        this.recoveryStore =
            recoveryStore ?? throw new ArgumentNullException(nameof(recoveryStore));
        this.batchFactory = batchFactory ?? throw new ArgumentNullException(nameof(batchFactory));
    }

    public async Task<BrewPlanFixtureUpdateResult> UpdateAsync(
        BrewPlanFixtureUpdateOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        var repositoryRoot = FindRepositoryRoot();
        ValidateStop(repositoryRoot);
        var expectedRegistryDirectory = Path.GetFullPath(
            ReadDatabaseRegistry.DefaultRegistryDirectory
        );
        var registryDirectory = string.IsNullOrWhiteSpace(options.RegistryDirectory)
            ? expectedRegistryDirectory
            : Path.GetFullPath(options.RegistryDirectory);
        if (
            !string.Equals(
                registryDirectory,
                expectedRegistryDirectory,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Registry path is not the repository-owned default."
            );
        }
        ReadSettingsPublisher.ValidateRegistryDirectory(registryDirectory, repositoryRoot);
        BrewPlanFixtureUpdateGuard.ValidateRecoveryMarkers(registryDirectory, options.Recover);
        BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
            options.EvidenceDirectory,
            repositoryRoot,
            options.Recover
        );
        BrewPlanFixtureUpdateGuard.ValidateSettingsPath(options.SettingsFile, repositoryRoot);
        ValidateEnvPath(options.EnvFile);
        await using var lifecycleLock = await ReadLifecycleLock.AcquireAsync(
            registryDirectory,
            cancellationToken: cancellationToken
        );
        ValidateStop(repositoryRoot);
        BrewPlanFixtureUpdateGuard.ValidateRecoveryMarkers(registryDirectory, options.Recover);
        var settings = ReadTestDatabaseSettings.FromSources(null, null, options.SettingsFile);
        EquipmentFixtureUpdateGuard.ValidateTargetIdentity(
            settings.DatabaseName,
            settings.Generation,
            settings.ReaderRoleName
        );
        var admin = TestDatabaseSettings.FromSources(null, null, options.EnvFile);
        BrewPlanFixtureUpdateGuard.ValidateManifests(
            ReadDatabaseManifest.LoadDefault(),
            new BrewPlanReadFixtureProfile().LoadExpectedManifest()
        );
        if (options.Recover)
        {
            var record = await this.recoveryStore.ReadValidatedAsync(
                options.SettingsFile,
                registryDirectory,
                options.EvidenceDirectory,
                cancellationToken
            );
            var recoveryBaseline = record.Baseline;
            var beforeSettingsPath = Path.Combine(options.EvidenceDirectory, "settings.before.env");
            settings = ReadTestDatabaseSettings.FromSources(null, null, beforeSettingsPath);
            EquipmentFixtureUpdateGuard.ValidateTargetIdentity(
                settings.DatabaseName,
                settings.Generation,
                settings.ReaderRoleName
            );
            var recoveryTargetBuilder = new NpgsqlConnectionStringBuilder(
                admin.AdminConnectionString
            )
            {
                Database = settings.DatabaseName,
                Pooling = false,
                Timeout = 10,
                CommandTimeout = 120,
            };
            string recoverySchema;
            await using (
                var recoveryMaintenance = await OpenMaintenanceAsync(admin, cancellationToken)
            )
            {
                var ownership = await SampleOwnershipAsync(
                    recoveryMaintenance,
                    settings,
                    cancellationToken
                );
                await using var source = new NpgsqlDataSourceBuilder(
                    recoveryTargetBuilder.ConnectionString
                ).Build();
                recoverySchema = (
                    await PostgresCatalogExporter.ExportAsync(source, "brew", cancellationToken)
                ).StructuralSha256;
                BrewPlanFixtureUpdateGuard.ValidateBaseline(
                    settings,
                    recoveryBaseline,
                    ownership,
                    recoverySchema
                );
                if (
                    await HasCompetingSessionsAsync(
                        recoveryMaintenance,
                        settings.DatabaseName,
                        cancellationToken
                    )
                )
                {
                    throw new InvalidOperationException(
                        "Competing target database connections are active before recovery."
                    );
                }
                var recoverySession = new NpgsqlFixtureSession(recoveryMaintenance, settings);
                var state = BrewPlanFixtureDataState.Baseline;
                await BrewPlanFixtureReaderGate.RunAsync(
                    settings,
                    recoveryBaseline,
                    recoverySession,
                    new NpgsqlFixtureSessionFactory(admin, settings),
                    async token =>
                    {
                        state = await ClassifyLockedAsync(admin, settings, token);
                    },
                    cancellationToken
                );

                var selectedSettings = CreateReaderSettings(
                    settings,
                    state == BrewPlanFixtureDataState.Candidate
                        ? ReadFixtureProfiles.BrewPlanId
                        : ReadFixtureProfiles.BaselineId
                );
                await ValidateReaderAsync(selectedSettings, cancellationToken);
                if (state == BrewPlanFixtureDataState.Baseline)
                {
                    await ValidateBaselineReaderHasNoPlanGrantsAsync(
                        selectedSettings,
                        cancellationToken
                    );
                }
                await this.recoveryStore.PublishAsync(
                    options.SettingsFile,
                    registryDirectory,
                    options.EvidenceDirectory,
                    state,
                    cancellationToken
                );
                await this.recoveryStore.CompleteAsync(
                    options.SettingsFile,
                    registryDirectory,
                    options.EvidenceDirectory,
                    state,
                    cancellationToken
                );
                return Result(
                    state == BrewPlanFixtureDataState.Baseline
                        ? BrewPlanFixtureUpdateGuard.BaselineHash
                        : record.TargetFixtureSha256,
                    true
                );
            }
        }
        var registryEntry = ReadDatabaseRegistry.FindEntry(
            registryDirectory,
            BrewPlanFixtureUpdateGuard.Generation
        );
        if (registryEntry is null)
        {
            throw new InvalidOperationException("Authorized baseline registry entry is missing.");
        }

        var baseline = registryEntry;
        await using var maintenanceConnection = await OpenMaintenanceAsync(
            admin,
            cancellationToken
        );
        var liveOwnership = await SampleOwnershipAsync(
            maintenanceConnection,
            settings,
            cancellationToken
        );
        var targetBuilder = new NpgsqlConnectionStringBuilder(admin.AdminConnectionString)
        {
            Database = settings.DatabaseName,
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 120,
        };
        string schemaHash;
        await using (
            var source = new NpgsqlDataSourceBuilder(targetBuilder.ConnectionString).Build()
        )
        {
            schemaHash = (
                await PostgresCatalogExporter.ExportAsync(source, "brew", cancellationToken)
            ).StructuralSha256;
        }
        BrewPlanFixtureUpdateGuard.ValidateBaseline(settings, baseline, liveOwnership, schemaHash);
        if (
            !await ScalarBoolAsync(
                maintenanceConnection,
                "SELECT rolcanlogin FROM pg_roles WHERE rolname = @name",
                settings.ReaderRoleName,
                cancellationToken
            )
        )
        {
            throw new InvalidOperationException("Reader role must have LOGIN before maintenance.");
        }
        if (
            await HasCompetingSessionsAsync(
                maintenanceConnection,
                settings.DatabaseName,
                cancellationToken
            )
        )
        {
            throw new InvalidOperationException(
                "Competing target database connections are active before maintenance."
            );
        }
        await ValidateReaderAsync(
            CreateReaderSettings(settings, ReadFixtureProfiles.BaselineId),
            cancellationToken
        );
        _ = await this.recoveryStore.PrepareAsync(
            options.SettingsFile,
            registryDirectory,
            options.EvidenceDirectory,
            baseline,
            cancellationToken
        );
        var normalSession = new NpgsqlFixtureSession(maintenanceConnection, settings);
        await BrewPlanFixtureReaderGate.RunAsync(
            settings,
            baseline,
            normalSession,
            new NpgsqlFixtureSessionFactory(admin, settings),
            async token =>
            {
                if (
                    await HasCompetingSessionsAsync(
                        maintenanceConnection,
                        settings.DatabaseName,
                        token
                    )
                )
                {
                    throw new InvalidOperationException(
                        "Target database acquired a connection after reader LOGIN was disabled."
                    );
                }

                await using var target = new NpgsqlConnection(targetBuilder.ConnectionString);
                await target.OpenAsync(token);
                await using var transaction = await target.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    token
                );
                await ExecuteAsync(
                    target,
                    transaction,
                    "SET LOCAL lock_timeout = '10s'; SET LOCAL statement_timeout = '120s'",
                    token
                );
                var tableNames = new BrewPlanReadFixtureProfile()
                    .LoadExpectedManifest()
                    .Tables.Select(table => table.TableName)
                    .ToArray();
                await ExecuteAsync(
                    target,
                    transaction,
                    "LOCK TABLE "
                        + string.Join(", ", tableNames.Select(name => "\"brew\".\"" + name + "\""))
                        + " IN ACCESS EXCLUSIVE MODE",
                    token
                );
                var before = await ClassifyAsync(target, token);
                if (before != BrewPlanFixtureDataState.Baseline)
                {
                    throw new InvalidOperationException(
                        "Locked target data changed from the exact baseline before mutation."
                    );
                }

                var affected = await ExecuteBatchAsync(target, transaction, token);
                BrewPlanFixtureUpdateGuard.ValidateAffectedRows(affected);
                await ExecuteAsync(
                    target,
                    transaction,
                    "GRANT SELECT ON TABLE brew.brew_plan_step, brew.brew_session TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
                    token
                );
                await ExecuteAsync(target, transaction, "SET CONSTRAINTS ALL IMMEDIATE", token);
                if (await ClassifyAsync(target, token) != BrewPlanFixtureDataState.Candidate)
                {
                    throw new InvalidOperationException(
                        "Committed transaction candidate verification failed."
                    );
                }

                await transaction.CommitAsync(token);
            },
            cancellationToken
        );

        var candidateSettings = CreateReaderSettings(settings, ReadFixtureProfiles.BrewPlanId);
        await ValidateReaderAsync(candidateSettings, cancellationToken);
        await this.recoveryStore.PublishAsync(
            options.SettingsFile,
            registryDirectory,
            options.EvidenceDirectory,
            BrewPlanFixtureDataState.Candidate,
            cancellationToken
        );
        await this.recoveryStore.CompleteAsync(
            options.SettingsFile,
            registryDirectory,
            options.EvidenceDirectory,
            BrewPlanFixtureDataState.Candidate,
            cancellationToken
        );
        return Result(BrewPlanFixtureUpdateGuard.CandidateHash, false);

        BrewPlanFixtureUpdateResult Result(string hash, bool recovered) =>
            new(
                settings.DatabaseName,
                settings.Generation,
                settings.ReaderRoleName,
                hash,
                recovered
            );
    }

    private async Task<IReadOnlyList<int>> ExecuteBatchAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken token
    )
    {
        await using var batch = this.batchFactory.CreateBatch();
        batch.Connection = connection;
        batch.Transaction = transaction;
        batch.Timeout = 30;
        await batch.ExecuteNonQueryAsync(token);
        var affected = new List<int>(batch.BatchCommands.Count);
        foreach (var command in batch.BatchCommands)
        {
            affected.Add(checked((int)command.RecordsAffected));
        }
        return affected;
    }

    private static async Task<BrewPlanFixtureDataState> ClassifyAsync(
        NpgsqlConnection connection,
        CancellationToken token
    )
    {
        var tables = await new BrewPlanReadFixtureProfile().ComputeLiveTableManifestsAsync(
            connection,
            token
        );
        return BrewPlanFixtureUpdateGuard.ClassifyData(tables);
    }

    private static async Task<BrewPlanFixtureDataState> ClassifyLockedAsync(
        TestDatabaseSettings admin,
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        await using var connection = await OpenTargetAdminAsync(admin, settings, token);
        if (await HasCompetingSessionsAsync(connection, settings.DatabaseName, token))
        {
            throw new InvalidOperationException(
                "Competing target database connections are active during recovery."
            );
        }
        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.Serializable,
            token
        );
        await ExecuteAsync(
            connection,
            transaction,
            "SET LOCAL lock_timeout = '10s'; SET LOCAL statement_timeout = '120s'",
            token
        );
        await LockAllTablesAsync(connection, transaction, token);
        var state = await ClassifyAsync(connection, token);
        await transaction.CommitAsync(token);
        return state;
    }

    private static async Task LockAllTablesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken token
    )
    {
        var tableNames = new BrewPlanReadFixtureProfile()
            .LoadExpectedManifest()
            .Tables.Select(table => table.TableName)
            .ToArray();
        await ExecuteAsync(
            connection,
            transaction,
            "LOCK TABLE "
                + string.Join(", ", tableNames.Select(name => "\"brew\".\"" + name + "\""))
                + " IN ACCESS EXCLUSIVE MODE",
            token
        );
    }

    private static ReadTestDatabaseSettings CreateReaderSettings(
        ReadTestDatabaseSettings settings,
        string profileId
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(settings.ReadConnectionString)
        {
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 120,
        };
        return ReadTestDatabaseSettings.Create(
            builder.ConnectionString,
            settings.Generation,
            settings.ExpectedDatabaseOid,
            settings.ExpectedReaderRoleOid,
            settings.ExpectedServerIdentity,
            settings.ExpectedOwnershipNonce,
            profileId
        );
    }

    private static async Task ValidateReaderAsync(
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        await using var readDatabase = new ReadTestDatabase(settings);
        _ = await readDatabase.ValidateAsync(token);
    }

    private static async Task ValidateBaselineReaderHasNoPlanGrantsAsync(
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        await using var connection = new NpgsqlConnection(settings.ReadConnectionString);
        await connection.OpenAsync(token);
        await using var command = new NpgsqlCommand(
            "SELECT has_table_privilege(current_user, 'brew.brew_plan_step', 'SELECT') OR has_table_privilege(current_user, 'brew.brew_session', 'SELECT')",
            connection
        );
        if ((bool)(await command.ExecuteScalarAsync(token) ?? true))
        {
            throw new InvalidOperationException(
                "Baseline reader unexpectedly has access to BrewPlan steps or sessions."
            );
        }
    }

    private static async Task VerifyReaderAsync(
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(settings.ReadConnectionString)
        {
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 120,
        };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(token);
        await VerifyReaderRoleAttributesAsync(connection, settings.ReaderRoleName, token);
        await using (
            var identity = new NpgsqlCommand(
                "SELECT session_user, current_user, pg_has_role(current_user, 'pg_read_all_data', 'MEMBER'), EXISTS (SELECT 1 FROM pg_auth_members WHERE member = (SELECT oid FROM pg_roles WHERE rolname = current_user))",
                connection
            )
        )
        {
            await using var reader = await identity.ExecuteReaderAsync(token);
            if (
                !await reader.ReadAsync(token)
                || reader.GetString(0) != settings.ReaderRoleName
                || reader.GetString(1) != settings.ReaderRoleName
                || reader.GetBoolean(2)
                || reader.GetBoolean(3)
            )
            {
                throw new InvalidOperationException(
                    "Reader identity or membership violates the pinned least-privilege profile."
                );
            }
        }
        foreach (var table in new BrewPlanReadFixtureProfile().LoadExpectedManifest().Tables)
        {
            await using var privilege = new NpgsqlCommand(
                "SELECT has_table_privilege(current_user, @table, 'SELECT'), has_table_privilege(current_user, @table, 'INSERT') OR has_table_privilege(current_user, @table, 'UPDATE') OR has_table_privilege(current_user, @table, 'DELETE') OR has_table_privilege(current_user, @table, 'TRUNCATE')",
                connection
            );
            privilege.Parameters.AddWithValue("table", "brew." + table.TableName);
            await using var reader = await privilege.ExecuteReaderAsync(token);
            if (!await reader.ReadAsync(token) || !reader.GetBoolean(0) || reader.GetBoolean(1))
            {
                throw new InvalidOperationException(
                    "Reader table grants do not match the read-only profile."
                );
            }
        }
        var manifests = await new BrewPlanReadFixtureProfile().ComputeLiveTableManifestsAsync(
            connection,
            token
        );
        if (
            BrewPlanFixtureUpdateGuard.ClassifyData(manifests) != BrewPlanFixtureDataState.Candidate
        )
        {
            throw new InvalidOperationException(
                "Reader could not verify the complete candidate fixture."
            );
        }
    }

    private static async Task VerifyBaselineReaderAsync(
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(settings.ReadConnectionString)
        {
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 120,
        };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(token);
        await VerifyReaderRoleAttributesAsync(connection, settings.ReaderRoleName, token);
        var expected = ReadDatabaseManifest.LoadDefault();
        var actual = await ReadFixtureData.ComputeLiveTableManifestsAsync(connection, token);
        var manifest = ReadDatabaseManifest.Create(
            expected.ManifestVersion,
            expected.SchemaSha256,
            expected.Migrations,
            ReadDatabaseManifest.ComputeFixtureSha256(actual),
            actual
        ) with
        {
            MigrationSourceSha256 = expected.MigrationSourceSha256,
            FixtureSourceSha256 = expected.FixtureSourceSha256,
        };
        if (!expected.Matches(manifest, out _))
        {
            throw new InvalidOperationException("Reader baseline fixture verification failed.");
        }
        foreach (var table in expected.Tables)
        {
            await using var command = new NpgsqlCommand(
                "SELECT has_table_privilege(current_user, @table, 'SELECT'), has_table_privilege(current_user, @table, 'INSERT') OR has_table_privilege(current_user, @table, 'UPDATE') OR has_table_privilege(current_user, @table, 'DELETE') OR has_table_privilege(current_user, @table, 'TRUNCATE')",
                connection
            );
            command.Parameters.AddWithValue("table", "brew." + table.TableName);
            await using var reader = await command.ExecuteReaderAsync(token);
            if (!await reader.ReadAsync(token) || !reader.GetBoolean(0) || reader.GetBoolean(1))
            {
                throw new InvalidOperationException(
                    "Reader baseline grants do not match the read-only profile."
                );
            }
        }
        await using var denied = new NpgsqlCommand(
            "SELECT has_table_privilege(current_user, 'brew.brew_plan_step', 'SELECT') OR has_table_privilege(current_user, 'brew.brew_session', 'SELECT')",
            connection
        );
        if ((bool)(await denied.ExecuteScalarAsync(token) ?? true))
        {
            throw new InvalidOperationException(
                "Baseline reader unexpectedly has access to BrewPlan steps or sessions."
            );
        }
    }

    private static async Task VerifyReaderRoleAttributesAsync(
        NpgsqlConnection connection,
        string expectedRole,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT session_user, current_user, pg_has_role(current_user, 'pg_read_all_data', 'MEMBER'), EXISTS (SELECT 1 FROM pg_auth_members WHERE member = (SELECT oid FROM pg_roles WHERE rolname = current_user)), r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls OR NOT r.rolcanlogin FROM pg_roles r WHERE r.rolname = current_user",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync(token);
        if (
            !await reader.ReadAsync(token)
            || reader.GetString(0) != expectedRole
            || reader.GetString(1) != expectedRole
            || reader.GetBoolean(2)
            || reader.GetBoolean(3)
            || reader.GetBoolean(4)
        )
        {
            throw new InvalidOperationException(
                "Reader role attributes or memberships violate the pinned least-privilege profile."
            );
        }
    }

    private static async Task<NpgsqlConnection> OpenTargetAdminAsync(
        TestDatabaseSettings admin,
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(admin.AdminConnectionString)
        {
            Database = settings.DatabaseName,
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 120,
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(token);
        return connection;
    }

    private static async Task<NpgsqlConnection> OpenMaintenanceAsync(
        TestDatabaseSettings admin,
        CancellationToken token
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(admin.AdminConnectionString)
        {
            Database = "postgres",
            Pooling = false,
            Timeout = 10,
            CommandTimeout = 60,
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(token);
        return connection;
    }

    private static async Task<EquipmentFixtureOwnershipSnapshot> SampleOwnershipAsync(
        NpgsqlConnection connection,
        ReadTestDatabaseSettings settings,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT current_setting('server_version_num'), (SELECT oid::bigint FROM pg_database WHERE datname=@db), shobj_description((SELECT oid FROM pg_database WHERE datname=@db), 'pg_database'), (SELECT oid::bigint FROM pg_roles WHERE rolname=@role), shobj_description((SELECT oid FROM pg_roles WHERE rolname=@role), 'pg_authid'), (SELECT system_identifier::text FROM pg_control_system())",
            connection
        );
        command.Parameters.AddWithValue("db", settings.DatabaseName);
        command.Parameters.AddWithValue("role", settings.ReaderRoleName);
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token) || reader.IsDBNull(1) || reader.IsDBNull(3))
        {
            throw new InvalidOperationException(
                "Live target identity could not be independently validated."
            );
        }

        return new EquipmentFixtureOwnershipSnapshot(
            settings.DatabaseName,
            Convert.ToUInt32(reader.GetInt64(1)),
            settings.ReaderRoleName,
            Convert.ToUInt32(reader.GetInt64(3)),
            reader.GetString(5),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(4) ? null : reader.GetString(4)
        );
    }

    private static async Task<bool> HasCompetingSessionsAsync(
        NpgsqlConnection connection,
        string dbName,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname=@name AND pid <> pg_backend_pid()",
            connection
        );
        command.Parameters.AddWithValue("name", dbName);
        return (long)(await command.ExecuteScalarAsync(token) ?? 0L) > 0;
    }

    private static async Task<bool> ScalarBoolAsync(
        NpgsqlConnection connection,
        string sql,
        string value,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("name", value);
        return (bool)(await command.ExecuteScalarAsync(token) ?? false);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 20 };
        await command.ExecuteNonQueryAsync(token);
    }

    private sealed class NpgsqlFixtureSession(
        NpgsqlConnection connection,
        ReadTestDatabaseSettings settings,
        bool ownsConnection = false
    ) : IBrewPlanFixtureReaderGateSession
    {
        public Task<EquipmentFixtureOwnershipSnapshot> ReadOwnershipAsync(
            CancellationToken cancellationToken
        ) => SampleOwnershipAsync(connection, settings, cancellationToken);

        public Task SetCanLoginAsync(bool canLogin, CancellationToken cancellationToken) =>
            ExecuteAsync(
                connection,
                "ALTER ROLE \"bbgetr_3569b40545ab702eed6149f26a7fb217\" "
                    + (canLogin ? "LOGIN" : "NOLOGIN"),
                cancellationToken
            );

        public ValueTask DisposeAsync() =>
            ownsConnection ? connection.DisposeAsync() : ValueTask.CompletedTask;
    }

    private sealed class NpgsqlFixtureSessionFactory(
        TestDatabaseSettings admin,
        ReadTestDatabaseSettings settings
    ) : IBrewPlanFixtureReaderGateSessionFactory
    {
        public async Task<IBrewPlanFixtureReaderGateSession> OpenFreshAsync(
            CancellationToken cancellationToken
        )
        {
            var connection = await OpenMaintenanceAsync(admin, cancellationToken);
            return new NpgsqlFixtureSession(connection, settings, true);
        }
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken token
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction)
        {
            CommandTimeout = 20,
        };
        await command.ExecuteNonQueryAsync(token);
    }

    private static void ValidateStop(string root)
    {
        if (File.Exists(Path.Combine(root, ".agent-exchange", "STOP")))
        {
            throw new InvalidOperationException("Maintenance is stopped by .agent-exchange/STOP.");
        }
    }

    private static void ValidateEnvPath(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                "Explicit administrator environment file does not exist."
            );
        }
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "AGENTS.md")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException("Repository root could not be resolved.");
    }
}
