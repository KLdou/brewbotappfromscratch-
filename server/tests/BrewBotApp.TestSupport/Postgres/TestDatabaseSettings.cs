using Npgsql;

namespace BrewBotApp.TestSupport.Postgres;

public sealed class TestDatabaseSettings
{
    private readonly string adminConnectionString;
    private readonly string redactedDescription;

    private TestDatabaseSettings(string adminConnectionString, string redactedDescription)
    {
        this.adminConnectionString = adminConnectionString;
        this.redactedDescription = redactedDescription;
    }

    internal string AdminConnectionString => this.adminConnectionString;
    public string RedactedDescription => this.redactedDescription;

    public override string ToString() => $"PostgreSQL test settings ({this.redactedDescription})";

    public static TestDatabaseSettings Load(string? envFilePath = null)
    {
        var processConnection = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_ADMIN_CONNECTION",
            EnvironmentVariableTarget.Process
        );
        var userConnection = Environment.GetEnvironmentVariable(
            "BREWBOT_TEST_ADMIN_CONNECTION",
            EnvironmentVariableTarget.User
        );
        var selectedEnvFile =
            envFilePath
            ?? Environment.GetEnvironmentVariable(
                "BREWBOT_TEST_ENV_FILE",
                EnvironmentVariableTarget.Process
            )
            ?? Environment.GetEnvironmentVariable(
                "BREWBOT_TEST_ENV_FILE",
                EnvironmentVariableTarget.User
            );
        return FromSources(processConnection, userConnection, selectedEnvFile);
    }

    internal static TestDatabaseSettings FromSources(
        string? processValue,
        string? userValue,
        string? envFilePath
    )
    {
        var connectionString = FirstNonBlank(processValue, userValue);
        if (connectionString is null && !string.IsNullOrWhiteSpace(envFilePath))
        {
            connectionString = ReadConnectionAssignment(envFilePath);
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL integration configuration is required. Set BREWBOT_TEST_ADMIN_CONNECTION or provide -EnvFile."
            );
        }

        if (ContainsPlaceholder(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL integration configuration contains a placeholder value."
            );
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception)
        {
            throw new InvalidOperationException("BREWBOT_TEST_ADMIN_CONNECTION is malformed.");
        }

        if (string.IsNullOrWhiteSpace(builder.Host) || string.IsNullOrWhiteSpace(builder.Username))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_ADMIN_CONNECTION must specify a host and username."
            );
        }

        // All administrative work is directed to PostgreSQL's maintenance database. The
        // database named in user configuration is never opened by this harness.
        builder.Database = "postgres";
        var description = $"Host={builder.Host};Port={builder.Port};Database=postgres";
        return new TestDatabaseSettings(builder.ConnectionString, description);
    }

    private static string? FirstNonBlank(string? processValue, string? userValue)
    {
        if (!string.IsNullOrWhiteSpace(processValue))
        {
            return processValue.Trim();
        }

        return string.IsNullOrWhiteSpace(userValue) ? null : userValue.Trim();
    }

    private static string? ReadConnectionAssignment(string path)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
        }
        catch (Exception)
        {
            throw new InvalidOperationException(
                "The configured environment file could not be read."
            );
        }

        string? value = null;
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (
                separator < 0
                || !string.Equals(
                    line[..separator].Trim(),
                    "BREWBOT_TEST_ADMIN_CONNECTION",
                    StringComparison.Ordinal
                )
            )
            {
                continue;
            }

            if (value is not null)
            {
                throw new InvalidOperationException(
                    "The environment file contains duplicate PostgreSQL setting assignments."
                );
            }

            value = line[(separator + 1)..].Trim();
            if (value.Length > 0 && value[0] is '\'' or '"')
            {
                var quote = value[0];
                if (value.Length < 2 || value[^1] != quote)
                {
                    throw new InvalidOperationException(
                        "The environment file contains a malformed PostgreSQL setting assignment."
                    );
                }

                value = value[1..^1];
            }
        }

        return value;
    }

    private static bool ContainsPlaceholder(string value) =>
        value.Contains("REPLACE_", StringComparison.OrdinalIgnoreCase)
        || value.Contains("CHANGEME", StringComparison.OrdinalIgnoreCase)
        || value.Contains("<YOUR_", StringComparison.OrdinalIgnoreCase);
}
