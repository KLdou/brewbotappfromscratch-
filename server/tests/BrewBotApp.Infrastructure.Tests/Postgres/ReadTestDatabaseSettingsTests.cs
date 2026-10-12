using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadTestDatabaseSettingsTests
{
    private const string validGen = "0123456789abcdef0123456789abcdef";
    private const string validConn =
        "Host=localhost;Port=5432;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=secret_reader_pass";

    [Fact]
    public void Missing_connection_string_throws_InvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(null, validGen, null)
        );
        Assert.Contains(
            "BREWBOT_TEST_READ_CONNECTION",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Missing_generation_throws_InvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(validConn, null, null)
        );
        Assert.Contains(
            "BREWBOT_TEST_READ_GENERATION",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Placeholder_connection_string_fails_without_exposing_the_secret()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                "REPLACE_WITH_PRIVATE_READ_CONNECTION",
                validGen,
                null
            )
        );
        Assert.DoesNotContain(
            "REPLACE_WITH_PRIVATE_READ_CONNECTION",
            ex.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Placeholder_generation_fails_without_exposing_the_secret()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(validConn, "REPLACE_WITH_PRIVATE_GENERATION", null)
        );
        Assert.DoesNotContain(
            "REPLACE_WITH_PRIVATE_GENERATION",
            ex.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Malformed_connection_string_throws_InvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                "this is definitely not a connection string =??",
                validGen,
                null
            )
        );
        Assert.Contains("malformed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Missing_host_or_username_throws_InvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                "Database=bbget_0123456789abcdef0123456789abcdef;Port=5432",
                validGen,
                null
            )
        );
        Assert.Contains("host", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Forbidden_database_names_are_rejected()
    {
        // Maintenance database "postgres"
        var ex1 = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=postgres;Username=bbgetr_{validGen};Password=pass",
                validGen,
                null
            )
        );
        Assert.Contains("bbget_", ex1.Message, StringComparison.OrdinalIgnoreCase);

        // Arbitrary legacy / app database
        var ex2 = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=brewbotapp;Username=bbgetr_{validGen};Password=pass",
                validGen,
                null
            )
        );
        Assert.Contains("bbget_", ex2.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Forbidden_role_names_are_rejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=bbget_{validGen};Username=postgres;Password=pass",
                validGen,
                null
            )
        );
        Assert.Contains("bbgetr_", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generation_must_be_32_lowercase_hex_characters()
    {
        // 31 characters
        Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                "Host=localhost;Database=bbget_0123;Username=bbgetr_0123;Password=pass",
                "0123456789abcdef0123456789abcde",
                null
            )
        );

        // Uppercase
        Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=bbget_{validGen};Username=bbgetr_{validGen};Password=pass",
                "0123456789ABCDEF0123456789ABCDEF",
                null
            )
        );

        // Non-hex
        Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=bbget_{validGen};Username=bbgetr_{validGen};Password=pass",
                "0123456789abcdef0123456789abcdeg",
                null
            )
        );
    }

    [Fact]
    public void Database_name_must_match_generation()
    {
        const string otherGen = "fedcba9876543210fedcba9876543210";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=bbget_{otherGen};Username=bbgetr_{validGen};Password=pass",
                validGen,
                null
            )
        );
        Assert.Contains("match", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Role_name_must_match_generation()
    {
        const string otherGen = "fedcba9876543210fedcba9876543210";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(
                $"Host=localhost;Database=bbget_{validGen};Username=bbgetr_{otherGen};Password=pass",
                validGen,
                null
            )
        );
        Assert.Contains("match", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Valid_settings_parse_successfully_and_redact_secrets()
    {
        var path = WriteValidSettingsFile();
        var settings = ReadTestDatabaseSettings.FromSources(null, null, path);

        Assert.Equal(validGen, settings.Generation);
        Assert.Equal($"bbget_{validGen}", settings.DatabaseName);
        Assert.Equal($"bbgetr_{validGen}", settings.ReaderRoleName);
        Assert.Contains("Host=localhost", settings.ReadConnectionString, StringComparison.Ordinal);

        Assert.DoesNotContain("secret_reader_pass", settings.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            "secret_reader_pass",
            settings.RedactedDescription,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"Database=bbget_{validGen}",
            settings.RedactedDescription,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"Username=bbgetr_{validGen}",
            settings.RedactedDescription,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Explicit_env_file_reads_connection_and_generation_and_strips_quotes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"brewbot-read-env-{Guid.NewGuid():N}.env");
        try
        {
            File.WriteAllText(path, "# Comment line\n" + ValidSettingsContents());

            var settings = ReadTestDatabaseSettings.FromSources(null, null, path);

            Assert.Equal(validGen, settings.Generation);
            Assert.Equal($"bbget_{validGen}", settings.DatabaseName);
            Assert.Equal($"bbgetr_{validGen}", settings.ReaderRoleName);
            Assert.DoesNotContain(
                "secret_reader_pass",
                settings.RedactedDescription,
                StringComparison.Ordinal
            );
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Missing_independent_identity_fails_closed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadTestDatabaseSettings.FromSources(validConn, validGen, null)
        );

        Assert.Contains("identity", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Env_file_rejects_administrator_or_unrecognized_keys()
    {
        var path = Path.Combine(Path.GetTempPath(), $"brewbot-read-env-{Guid.NewGuid():N}.env");
        try
        {
            File.WriteAllText(
                path,
                ValidSettingsContents()
                    + "BREWBOT_TEST_ADMIN_CONNECTION=secret\n"
                    + "OTHER=private\n"
            );

            var ex = Assert.Throws<InvalidOperationException>(() =>
                ReadTestDatabaseSettings.FromSources(null, null, path)
            );

            Assert.DoesNotContain("secret", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Settings_publisher_rejects_example_env_target()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ReadSettingsPublisher.ValidateTargetFilePath(
                Path.Combine(FindRepositoryRoot(), ".env.example"),
                FindRepositoryRoot()
            )
        );

        Assert.Contains(".env.get-tests.local", exception.Message, StringComparison.Ordinal);
    }

    private static string WriteValidSettingsFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"brewbot-read-env-{Guid.NewGuid():N}.env");
        File.WriteAllText(path, ValidSettingsContents());
        return path;
    }

    private static string ValidSettingsContents() =>
        $"BREWBOT_TEST_READ_CONNECTION=\"{validConn}\"\n"
        + $"BREWBOT_TEST_READ_GENERATION=\"{validGen}\"\n"
        + "BREWBOT_TEST_READ_DATABASE_OID=123\n"
        + "BREWBOT_TEST_READ_ROLE_OID=456\n"
        + "BREWBOT_TEST_READ_SERVER_IDENTITY=789\n"
        + "BREWBOT_TEST_READ_NONCE=0123456789abcdef0123456789abcdef0123456789abcdef\n";

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Repository root was not found.");
    }
}
