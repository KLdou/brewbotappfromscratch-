using BrewBotApp.TestSupport.Postgres;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class TestDatabaseSettingsTests
{
    [Fact]
    public void Process_setting_takes_precedence_and_admin_target_is_postgres()
    {
        var settings = TestDatabaseSettings.FromSources(
            "Host=process-db;Username=admin;Password=process-secret;Database=legacy_app",
            "Host=user-db;Username=admin;Password=user-secret;Database=postgres",
            null
        );

        Assert.Contains(
            "Host=process-db",
            settings.AdminConnectionString,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Database=postgres",
            settings.AdminConnectionString,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "legacy_app",
            settings.AdminConnectionString,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("process-secret", settings.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            "Username=admin",
            settings.ToString(),
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            "process-secret",
            settings.RedactedDescription,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void User_setting_is_used_when_process_setting_is_absent()
    {
        var settings = TestDatabaseSettings.FromSources(
            null,
            "Host=user-db;Username=admin;Password=user-secret;Database=postgres",
            null
        );

        Assert.Contains("Host=user-db", settings.AdminConnectionString, StringComparison.Ordinal);
    }

    [Fact]
    public void Placeholder_values_fail_without_exposing_the_value()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            TestDatabaseSettings.FromSources("REPLACE_WITH_PRIVATE_VALUE", null, null)
        );

        Assert.DoesNotContain(
            "REPLACE_WITH_PRIVATE_VALUE",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Explicit_env_file_reads_only_connection_assignment_and_strips_quotes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"brewbot-env-{Guid.NewGuid():N}.env");
        try
        {
            File.WriteAllText(
                path,
                "IGNORED=$(throw-away)\nBREWBOT_TEST_ADMIN_CONNECTION=\"Host=file-db;Username=admin;Password=file-secret;Database=postgres\"\n"
            );
            var settings = TestDatabaseSettings.FromSources(null, null, path);

            Assert.Contains(
                "Host=file-db",
                settings.AdminConnectionString,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("file-secret", settings.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
