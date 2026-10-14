using System.Text.RegularExpressions;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ReadTestDatabaseSettings
{
    private static readonly Regex hexRegex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);

    private readonly string readConnectionString;
    private readonly string generation;
    private readonly string databaseName;
    private readonly string readerRoleName;
    private readonly string redactedDescription;
    private readonly uint? expectedDatabaseOid;
    private readonly uint? expectedReaderRoleOid;
    private readonly string? expectedServerIdentity;
    private readonly string? expectedOwnershipNonce;
    private readonly string fixtureProfileId;

    private ReadTestDatabaseSettings(
        string readConnectionString,
        string generation,
        string databaseName,
        string readerRoleName,
        string redactedDescription,
        uint? expectedDatabaseOid = null,
        uint? expectedReaderRoleOid = null,
        string? expectedServerIdentity = null,
        string? expectedOwnershipNonce = null,
        string fixtureProfileId = ReadFixtureProfiles.BaselineId
    )
    {
        this.readConnectionString = readConnectionString;
        this.generation = generation;
        this.databaseName = databaseName;
        this.readerRoleName = readerRoleName;
        this.redactedDescription = redactedDescription;
        this.expectedDatabaseOid = expectedDatabaseOid;
        this.expectedReaderRoleOid = expectedReaderRoleOid;
        this.expectedServerIdentity = expectedServerIdentity;
        this.expectedOwnershipNonce = expectedOwnershipNonce;
        this.fixtureProfileId = fixtureProfileId;
    }

    public string ReadConnectionString => this.readConnectionString;
    public string Generation => this.generation;
    public string DatabaseName => this.databaseName;
    public string ReaderRoleName => this.readerRoleName;
    public string RedactedDescription => this.redactedDescription;
    public uint? ExpectedDatabaseOid => this.expectedDatabaseOid;
    public uint? ExpectedReaderRoleOid => this.expectedReaderRoleOid;
    public string? ExpectedServerIdentity => this.expectedServerIdentity;
    public string? ExpectedOwnershipNonce => this.expectedOwnershipNonce;
    public string FixtureProfileId => this.fixtureProfileId;

    public override string ToString() => $"PostgreSQL read settings ({this.redactedDescription})";

    public static ReadTestDatabaseSettings Create(
        string readConnectionString,
        string generation,
        uint? expectedDatabaseOid = null,
        uint? expectedReaderRoleOid = null,
        string? expectedServerIdentity = null,
        string? expectedOwnershipNonce = null,
        string? fixtureProfileId = null
    )
    {
        var selectedProfile = ReadFixtureProfiles.Resolve(fixtureProfileId).Id;
        var builder = new NpgsqlConnectionStringBuilder(readConnectionString);
        var dbName = builder.Database ?? $"bbget_{generation}";
        var roleName = builder.Username ?? $"bbgetr_{generation}";
        var redacted = new NpgsqlConnectionStringBuilder(builder.ConnectionString);
        if (!string.IsNullOrEmpty(redacted.Password))
        {
            redacted.Password = "[REDACTED]";
        }
        var redactedDescription =
            $"Host={redacted.Host};Port={redacted.Port};Database={redacted.Database};Username={redacted.Username}";

        return new ReadTestDatabaseSettings(
            builder.ConnectionString,
            generation,
            dbName,
            roleName,
            redactedDescription,
            expectedDatabaseOid,
            expectedReaderRoleOid,
            expectedServerIdentity,
            expectedOwnershipNonce,
            selectedProfile
        );
    }

    public static ReadTestDatabaseSettings Load(string? envFilePath = null)
    {
        var processConn = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_CONNECTION",
            EnvironmentVariableTarget.Process
        );
        var userConn = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_CONNECTION",
            EnvironmentVariableTarget.User
        );

        var processGen = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_GENERATION",
            EnvironmentVariableTarget.Process
        );
        var userGen = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_GENERATION",
            EnvironmentVariableTarget.User
        );
        var processProfile = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_FIXTURE_PROFILE",
            EnvironmentVariableTarget.Process
        );
        var userProfile = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_READ_FIXTURE_PROFILE",
            EnvironmentVariableTarget.User
        );

        var selectedEnvFile =
            envFilePath
            ?? Environment.GetEnvironmentVariable(
                "BREWBOT_TEST_READ_ENV_FILE",
                EnvironmentVariableTarget.Process
            )
            ?? Environment.GetEnvironmentVariable(
                "BREWBOT_TEST_READ_ENV_FILE",
                EnvironmentVariableTarget.User
            );

        var conn = FirstNonBlank(processConn, userConn);
        var gen = FirstNonBlank(processGen, userGen);

        return FromSources(conn, gen, selectedEnvFile, processProfile ?? userProfile);
    }

    public static ReadTestDatabaseSettings FromSources(
        string? connectionString,
        string? generation,
        string? envFilePath = null,
        string? fixtureProfileId = null
    )
    {
        var explicitProfile = fixtureProfileId;
        var conn = connectionString?.Trim();
        var gen = generation?.Trim();
        uint? expDbOid = null;
        uint? expRoleOid = null;
        string? expServerId = null;
        string? expNonce = null;
        string? fileProfile = null;

        if (!string.IsNullOrWhiteSpace(envFilePath) && File.Exists(envFilePath))
        {
            var parsed = ReadEnvFile(envFilePath);
            conn ??= parsed.ConnectionString;
            gen ??= parsed.Generation;
            expDbOid = parsed.DatabaseOid;
            expRoleOid = parsed.RoleOid;
            expServerId = parsed.ServerIdentity;
            expNonce = parsed.Nonce;
            fileProfile = parsed.FixtureProfileId;
        }

        var selectedProfile = ReadFixtureProfiles.Resolve(explicitProfile ?? fileProfile).Id;

        if (string.IsNullOrWhiteSpace(conn))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test connection string is missing. Configure BREWBOT_TEST_READ_CONNECTION or provide a valid .env.get-tests.local file."
            );
        }

        if (string.IsNullOrWhiteSpace(gen))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test generation is missing. Configure BREWBOT_TEST_READ_GENERATION or provide a valid .env.get-tests.local file."
            );
        }

        if (ContainsPlaceholder(conn) || ContainsPlaceholder(gen))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test settings contain placeholder values. Run 'prepare-get-database' to generate real credentials."
            );
        }

        if (!hexRegex.IsMatch(gen))
        {
            throw new InvalidOperationException(
                $"PostgreSQL read test generation '{gen}' is invalid. It must be a 32-character lowercase hex string."
            );
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(conn);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(
                $"PostgreSQL read test connection string is malformed: {ex.Message}",
                ex
            );
        }

        var host = builder.Host?.Trim();
        var dbName = builder.Database?.Trim();
        var roleName = builder.Username?.Trim();

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test connection string must specify a host."
            );
        }

        if (string.IsNullOrWhiteSpace(dbName))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test connection string must specify a database name."
            );
        }

        if (string.IsNullOrWhiteSpace(roleName))
        {
            throw new InvalidOperationException(
                "PostgreSQL read test connection string must specify a username/role."
            );
        }

        var expectedDb = $"bbget_{gen}";
        if (!string.Equals(dbName, expectedDb, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Database name '{dbName}' does not match generation '{gen}'. Expected '{expectedDb}'."
            );
        }

        var expectedRole = $"bbgetr_{gen}";
        if (!string.Equals(roleName, expectedRole, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Reader role '{roleName}' does not match generation '{gen}'. Expected '{expectedRole}'."
            );
        }

        if (
            expDbOid is null
            || expRoleOid is null
            || string.IsNullOrWhiteSpace(expServerId)
            || string.IsNullOrWhiteSpace(expNonce)
        )
        {
            throw new InvalidOperationException(
                "PostgreSQL read settings are missing the independent database identity (database OID, role OID, server identity, and ownership nonce). Re-publish settings from the verified registry."
            );
        }

        var redacted = new NpgsqlConnectionStringBuilder(builder.ConnectionString);
        if (!string.IsNullOrEmpty(redacted.Password))
        {
            redacted.Password = "[REDACTED]";
        }

        var redactedDescription =
            $"Host={redacted.Host};Port={redacted.Port};Database={redacted.Database};Username={redacted.Username}";

        return new ReadTestDatabaseSettings(
            builder.ConnectionString,
            gen,
            dbName,
            roleName,
            redactedDescription,
            expDbOid,
            expRoleOid,
            expServerId,
            expNonce,
            selectedProfile
        );
    }

    private static (
        string? ConnectionString,
        string? Generation,
        uint? DatabaseOid,
        uint? RoleOid,
        string? ServerIdentity,
        string? Nonce,
        string? FixtureProfileId
    ) ReadEnvFile(string path)
    {
        if (!File.Exists(path))
        {
            return (null, null, null, null, null, null, null);
        }

        string? conn = null;
        string? gen = null;
        uint? dbOid = null;
        uint? roleOid = null;
        string? serverId = null;
        string? nonce = null;
        string? fixtureProfileId = null;

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                throw new InvalidOperationException(
                    "Read settings file contains an unrecognized line."
                );
            }

            var key = line[..separator].Trim();
            var val = line[(separator + 1)..].Trim();
            var isProfileKey = string.Equals(
                key,
                "BREWBOT_TEST_READ_FIXTURE_PROFILE",
                StringComparison.OrdinalIgnoreCase
            );

            if (
                (val.StartsWith('"') && val.EndsWith('"') && val.Length >= 2)
                || (val.StartsWith('\'') && val.EndsWith('\'') && val.Length >= 2)
            )
            {
                val = val[1..^1];
                if (!isProfileKey)
                {
                    val = val.Trim();
                }
            }

            if (
                string.Equals(
                    key,
                    "BREWBOT_TEST_READ_CONNECTION",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (conn is not null)
                {
                    throw new InvalidOperationException("Read settings contain duplicate keys.");
                }
                conn = val;
            }
            else if (
                string.Equals(
                    key,
                    "BREWBOT_TEST_READ_GENERATION",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (gen is not null)
                {
                    throw new InvalidOperationException("Read settings contain duplicate keys.");
                }
                gen = val;
            }
            else if (
                string.Equals(
                    key,
                    "BREWBOT_TEST_READ_DATABASE_OID",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (dbOid is not null || !uint.TryParse(val, out var parsedDbOid))
                {
                    throw new InvalidOperationException(
                        "Read settings contain invalid or duplicate identity values."
                    );
                }
                dbOid = parsedDbOid;
            }
            else if (
                string.Equals(key, "BREWBOT_TEST_READ_ROLE_OID", StringComparison.OrdinalIgnoreCase)
            )
            {
                if (roleOid is not null || !uint.TryParse(val, out var parsedRoleOid))
                {
                    throw new InvalidOperationException(
                        "Read settings contain invalid or duplicate identity values."
                    );
                }
                roleOid = parsedRoleOid;
            }
            else if (
                string.Equals(
                    key,
                    "BREWBOT_TEST_READ_SERVER_IDENTITY",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (serverId is not null)
                {
                    throw new InvalidOperationException("Read settings contain duplicate keys.");
                }
                serverId = val;
            }
            else if (
                string.Equals(key, "BREWBOT_TEST_READ_NONCE", StringComparison.OrdinalIgnoreCase)
            )
            {
                if (nonce is not null)
                {
                    throw new InvalidOperationException("Read settings contain duplicate keys.");
                }
                nonce = val;
            }
            else if (
                string.Equals(
                    key,
                    "BREWBOT_TEST_READ_FIXTURE_PROFILE",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (fixtureProfileId is not null)
                {
                    throw new InvalidOperationException("Read settings contain duplicate keys.");
                }
                fixtureProfileId = val;
            }
            else
            {
                throw new InvalidOperationException(
                    "Read settings contain an administrator or unrecognized key."
                );
            }
        }

        if (
            dbOid == 0
            || roleOid == 0
            || string.IsNullOrWhiteSpace(serverId)
            || string.IsNullOrWhiteSpace(nonce)
        )
        {
            throw new InvalidOperationException(
                "Read settings contain incomplete independent identity values."
            );
        }

        if (fixtureProfileId is not null)
        {
            _ = ReadFixtureProfiles.Resolve(fixtureProfileId);
        }

        return (conn, gen, dbOid, roleOid, serverId, nonce, fixtureProfileId);
    }

    private static string? FirstNonBlank(string? a, string? b)
    {
        if (!string.IsNullOrWhiteSpace(a))
        {
            return a.Trim();
        }

        if (!string.IsNullOrWhiteSpace(b))
        {
            return b.Trim();
        }

        return null;
    }

    private static bool ContainsPlaceholder(string value)
    {
        return value.Contains("REPLACE_WITH_", StringComparison.OrdinalIgnoreCase)
            || value.Contains("<change-me>", StringComparison.OrdinalIgnoreCase);
    }
}
