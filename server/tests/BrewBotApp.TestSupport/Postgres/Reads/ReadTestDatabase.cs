using System.Data;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Schema;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ReadTestDatabase : IReadTestDatabase
{
    private readonly ReadTestDatabaseSettings settings;
    private readonly ReadDatabaseManifest expectedManifest;
    private readonly IReadFixtureProfile fixtureProfile;
    private readonly NpgsqlDataSource dataSource;

    public ReadTestDatabase(
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest? expectedManifest = null,
        IReadFixtureProfile? fixtureProfile = null
    )
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.fixtureProfile =
            fixtureProfile ?? ReadFixtureProfiles.Resolve(this.settings.FixtureProfileId);
        var configuredProfile = ReadFixtureProfiles.Resolve(this.settings.FixtureProfileId);
        if (!string.Equals(this.fixtureProfile.Id, configuredProfile.Id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Read fixture profile does not match the selected settings profile."
            );
        }
        _ = ReadFixtureProfiles.Resolve(this.fixtureProfile.Id);
        var fixedManifest = this.fixtureProfile.LoadExpectedManifest();
        if (expectedManifest is not null && !fixedManifest.Matches(expectedManifest, out _))
        {
            throw new InvalidOperationException(
                "Expected read manifest does not match the selected fixture profile."
            );
        }
        this.expectedManifest = expectedManifest ?? fixedManifest;
        this.dataSource = NpgsqlDataSource.Create(this.settings.ReadConnectionString);
    }

    public NpgsqlDataSource DataSource => this.dataSource;

    public async Task<ReadDatabaseIdentity> ValidateAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (
            !this.settings.ExpectedDatabaseOid.HasValue
            || !this.settings.ExpectedReaderRoleOid.HasValue
            || string.IsNullOrWhiteSpace(this.settings.ExpectedServerIdentity)
            || string.IsNullOrWhiteSpace(this.settings.ExpectedOwnershipNonce)
        )
        {
            throw new InvalidOperationException(
                "Independent persistent GET identity is missing; refusing database preflight."
            );
        }
        var preflightSw = System.Diagnostics.Stopwatch.StartNew();
        await using var connection = await this.dataSource.OpenConnectionAsync(cancellationToken);

        // 1. Server identity
        string serverIdentity;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT system_identifier::text FROM pg_control_system()",
                connection
            )
        )
        {
            var raw = await cmd.ExecuteScalarAsync(cancellationToken);
            serverIdentity =
                raw?.ToString()
                ?? throw new InvalidOperationException(
                    "Failed to read server identity via pg_control_system()."
                );
        }

        if (
            !string.Equals(
                serverIdentity,
                this.settings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Server identity mismatch: expected '{this.settings.ExpectedServerIdentity}', live '{serverIdentity}'."
            );
        }

        // 2. Database identity and OID
        uint databaseOid;
        string currentDatabase;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT oid, current_database() FROM pg_database WHERE datname = current_database()",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Failed to read current database identity.");
            }

            databaseOid = Convert.ToUInt32(reader.GetValue(0));
            currentDatabase = reader.GetString(1);
        }

        if (!string.Equals(currentDatabase, this.settings.DatabaseName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Current database '{currentDatabase}' does not match expected database name '{this.settings.DatabaseName}'."
            );
        }

        if (databaseOid != this.settings.ExpectedDatabaseOid.Value)
        {
            throw new InvalidOperationException(
                $"Database OID mismatch: expected '{this.settings.ExpectedDatabaseOid.Value}', live '{databaseOid}'."
            );
        }

        // 3. Database ownership separation: reader must NOT own the database
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT r.rolname FROM pg_database d JOIN pg_roles r ON d.datdba = r.oid WHERE d.datname = current_database()",
                connection
            )
        )
        {
            var dbOwner = (string)(await cmd.ExecuteScalarAsync(cancellationToken))!;
            if (
                string.Equals(
                    dbOwner,
                    this.settings.ReaderRoleName,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"Reader role '{this.settings.ReaderRoleName}' is the database owner, violating read-only isolation."
                );
            }
        }

        // 4. Reader role identity, OID and security flags
        uint roleOid;
        string currentRole;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT oid, rolname, rolsuper, rolcreatedb, rolcreaterole, rolinherit, rolreplication, rolbypassrls, rolcanlogin FROM pg_roles WHERE rolname = current_user",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Failed to read current role identity.");
            }

            roleOid = Convert.ToUInt32(reader.GetValue(0));
            currentRole = reader.GetString(1);
            var isSuper = reader.GetBoolean(2);
            var canCreateDb = reader.GetBoolean(3);
            var canCreateRole = reader.GetBoolean(4);
            var canInherit = reader.GetBoolean(5);
            var canReplication = reader.GetBoolean(6);
            var canBypassRls = reader.GetBoolean(7);
            var canLogin = reader.GetBoolean(8);

            if (!string.Equals(currentRole, this.settings.ReaderRoleName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Current role '{currentRole}' does not match expected role name '{this.settings.ReaderRoleName}'."
                );
            }

            if (
                isSuper
                || canCreateDb
                || canCreateRole
                || canInherit
                || canReplication
                || canBypassRls
                || !canLogin
            )
            {
                throw new InvalidOperationException(
                    $"Reader role '{currentRole}' has elevated or invalid flags (Super={isSuper}, Inherit={canInherit}, CreateDb={canCreateDb}, CreateRole={canCreateRole}, BypassRls={canBypassRls})."
                );
            }
        }

        if (roleOid != this.settings.ExpectedReaderRoleOid.Value)
        {
            throw new InvalidOperationException(
                $"Reader role OID mismatch: expected '{this.settings.ExpectedReaderRoleOid.Value}', live '{roleOid}'."
            );
        }

        // 5. Reader role memberships check: reader must NOT inherit or belong to other roles
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT r.rolname FROM pg_auth_members m JOIN pg_roles r ON m.roleid = r.oid WHERE m.member = (SELECT oid FROM pg_roles WHERE rolname = current_user)",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                var grantedRole = reader.GetString(0);
                throw new InvalidOperationException(
                    $"Reader role '{currentRole}' has unexpected membership in role '{grantedRole}', violating least privilege."
                );
            }
        }

        // 6. Ownership marker check
        string markerNonce;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()",
                connection
            )
        )
        {
            var rawComment = await cmd.ExecuteScalarAsync(cancellationToken);
            var comment = rawComment?.ToString();
            var expectedPrefix = $"BrewBotAppRead:v1:{this.settings.Generation}:";

            if (
                string.IsNullOrEmpty(comment)
                || !comment.StartsWith(expectedPrefix, StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    $"Database comment '{comment ?? "<NULL>"}' does not contain valid ownership marker for generation '{this.settings.Generation}'."
                );
            }

            markerNonce = comment[expectedPrefix.Length..];

            if (
                !string.Equals(
                    markerNonce,
                    this.settings.ExpectedOwnershipNonce,
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidOperationException(
                    $"Ownership marker nonce mismatch: expected '{this.settings.ExpectedOwnershipNonce}', live '{markerNonce}'."
                );
            }
        }

        // 7. Database and schema privileges
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT has_database_privilege(current_user, current_database(), 'CONNECT'), "
                    + "has_database_privilege(current_user, current_database(), 'CREATE'), "
                    + "has_database_privilege(current_user, current_database(), 'TEMP'), "
                    + "has_schema_privilege(current_user, 'brew', 'USAGE'), "
                    + "has_schema_privilege(current_user, 'brew', 'CREATE'), "
                    + "has_schema_privilege(current_user, 'public', 'CREATE')",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "Failed to check database and schema privileges."
                );
            }

            var canConnect = reader.GetBoolean(0);
            var canCreateInDb = reader.GetBoolean(1);
            var canTemp = reader.GetBoolean(2);
            var canUseSchema = reader.GetBoolean(3);
            var canCreateInSchema = reader.GetBoolean(4);
            var canCreateInPublic = reader.GetBoolean(5);

            if (
                !canConnect
                || canCreateInDb
                || canTemp
                || !canUseSchema
                || canCreateInSchema
                || canCreateInPublic
            )
            {
                throw new InvalidOperationException(
                    $"Reader role has invalid database/schema privileges (Connect={canConnect}, DbCreate={canCreateInDb}, Temp={canTemp}, SchemaUsage={canUseSchema}, SchemaCreate={canCreateInSchema}, PublicCreate={canCreateInPublic})."
                );
            }
        }

        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname FROM pg_namespace n WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND (n.nspowner = (SELECT oid FROM pg_roles WHERE rolname = current_user) OR has_schema_privilege(current_user, n.oid, 'CREATE')) LIMIT 1",
                connection
            )
        )
        {
            var unsafeSchema = await cmd.ExecuteScalarAsync(cancellationToken);
            if (unsafeSchema is not null and not DBNull)
            {
                throw new InvalidOperationException(
                    $"Reader role owns or can create objects in application schema '{unsafeSchema}'."
                );
            }
        }

        // 8. Required table privileges (SELECT only, no INSERT/UPDATE/DELETE/TRUNCATE)
        foreach (var table in this.expectedManifest.Tables)
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT has_table_privilege(current_user, '\"brew\".\"' || @t || '\"', 'SELECT'), "
                    + "has_table_privilege(current_user, '\"brew\".\"' || @t || '\"', 'INSERT'), "
                    + "has_table_privilege(current_user, '\"brew\".\"' || @t || '\"', 'UPDATE'), "
                    + "has_table_privilege(current_user, '\"brew\".\"' || @t || '\"', 'DELETE'), "
                    + "has_table_privilege(current_user, '\"brew\".\"' || @t || '\"', 'TRUNCATE')",
                connection
            );
            cmd.Parameters.AddWithValue("t", table.TableName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Failed to check table privileges for '{table.TableName}'."
                );
            }

            var canSelect = reader.GetBoolean(0);
            var canInsert = reader.GetBoolean(1);
            var canUpdate = reader.GetBoolean(2);
            var canDelete = reader.GetBoolean(3);
            var canTruncate = reader.GetBoolean(4);

            if (!canSelect || canInsert || canUpdate || canDelete || canTruncate)
            {
                throw new InvalidOperationException(
                    $"Reader role has invalid privileges on table '{table.TableName}' (SELECT={canSelect}, INSERT={canInsert}, UPDATE={canUpdate}, DELETE={canDelete}, TRUNCATE={canTruncate})."
                );
            }
        }

        // 9. Check effective read-only ACLs throughout every non-system schema.
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND c.relkind IN ('r','p','v','m','f') AND (pg_has_role(current_user, c.relowner, 'MEMBER') OR has_table_privilege(current_user, c.oid, 'INSERT') OR has_table_privilege(current_user, c.oid, 'UPDATE') OR has_table_privilege(current_user, c.oid, 'DELETE') OR has_table_privilege(current_user, c.oid, 'TRUNCATE') OR has_table_privilege(current_user, c.oid, 'REFERENCES') OR has_table_privilege(current_user, c.oid, 'TRIGGER') OR has_table_privilege(current_user, c.oid, 'MAINTAIN') OR has_any_column_privilege(current_user, c.oid, 'INSERT') OR has_any_column_privilege(current_user, c.oid, 'UPDATE') OR has_any_column_privilege(current_user, c.oid, 'REFERENCES')) LIMIT 1",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                var badTable = reader.GetString(0);
                throw new InvalidOperationException(
                    $"Reader role has mutation privileges or ownership on relation '{badTable}'."
                );
            }
        }

        // 10. Sequences privileges check: reader must NOT have USAGE or UPDATE on sequences
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND c.relkind = 'S' AND (pg_has_role(current_user, c.relowner, 'MEMBER') OR has_sequence_privilege(current_user, c.oid, 'USAGE') OR has_sequence_privilege(current_user, c.oid, 'UPDATE')) LIMIT 1",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                var badSeq = reader.GetString(0);
                throw new InvalidOperationException(
                    $"Reader role has unexpected privilege on sequence '{badSeq}' in schema 'brew'."
                );
            }
        }

        // 11. Application routines must not be executable and no security-definer path may be callable.
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || p.proname FROM pg_proc p JOIN pg_namespace n ON p.pronamespace = n.oid WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND has_function_privilege(current_user, p.oid, 'EXECUTE') LIMIT 1",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                var badProc = reader.GetString(0);
                throw new InvalidOperationException(
                    $"Reader role can execute SECURITY DEFINER routine '{badProc}' in schema 'brew'."
                );
            }
        }

        // 12. Migrations check
        var liveMigrations = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"MigrationId\" FROM \"public\".\"__EFMigrationsHistory\" ORDER BY \"MigrationId\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                liveMigrations.Add(reader.GetString(0));
            }
        }

        // 13. Structural schema hash
        var snapshot = await PostgresCatalogExporter.ExportAsync(
            this.dataSource,
            "brew",
            cancellationToken
        );
        if (
            !string.Equals(
                snapshot.StructuralSha256,
                this.expectedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Structural schema hash mismatch: expected '{this.expectedManifest.SchemaSha256}', live '{snapshot.StructuralSha256}'."
            );
        }

        // 14. Fixture content verification: live fixture SHA is independently computed
        var liveTables = await this.fixtureProfile.ComputeLiveTableManifestsAsync(
            connection,
            cancellationToken
        );
        var liveManifest = this.fixtureProfile.CreateCurrentManifest(
            snapshot.StructuralSha256,
            liveMigrations.OrderBy(value => value, StringComparer.Ordinal),
            liveTables
        );
        var liveFixtureSha = liveManifest.FixtureSha256;

        if (!this.expectedManifest.Matches(liveManifest, out var driftReason))
        {
            throw new InvalidOperationException(
                $"Persistent read database drift detected: {driftReason}"
            );
        }

        preflightSw.Stop();
        Console.WriteLine(
            $"[preflight] Completed 14-step SELECT-only preflight in {preflightSw.ElapsedMilliseconds}ms"
        );

        return new ReadDatabaseIdentity(
            this.settings.Generation,
            currentDatabase,
            databaseOid,
            currentRole,
            roleOid,
            serverIdentity,
            markerNonce,
            snapshot.StructuralSha256,
            liveFixtureSha
        );
    }

    public async ValueTask DisposeAsync()
    {
        await this.dataSource.DisposeAsync();
    }
}
