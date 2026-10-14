using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

[CollectionDefinition("Read fixture profile environment", DisableParallelization = true)]
public sealed class ReadFixtureProfileEnvironmentCollection;

[Collection("Read fixture profile environment")]
public sealed class ReadFixtureProfileEnvironmentTests
{
    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\r\n")]
    [InlineData(" brew-plan-v1 ")]
    [InlineData("baseline-v1 ")]
    public void Nonexact_process_profile_is_rejected_instead_of_normalizing_or_defaulting(
        string profile
    )
    {
        WithProcessSettings(
            profile,
            () => Assert.Throws<InvalidOperationException>(() => ReadTestDatabaseSettings.Load())
        );
    }

    [Theory]
    [InlineData("baseline-v1")]
    [InlineData("brew-plan-v1")]
    public void Exact_process_profile_remains_selectable(string profile)
    {
        WithProcessSettings(
            profile,
            () => Assert.Equal(profile, ReadTestDatabaseSettings.Load().FixtureProfileId)
        );
    }

    [Theory]
    [InlineData(" brew-plan-v1 ")]
    [InlineData("brew-plan-v1 ")]
    [InlineData(" baseline-v1")]
    public void Quoted_file_profile_padding_rejects_even_with_an_explicit_valid_override(
        string profile
    )
    {
        WithProcessSettings(
            "baseline-v1",
            () =>
            {
                var path = Environment.GetEnvironmentVariable("BREWBOT_TEST_READ_ENV_FILE")!;
                var text = File.ReadAllText(path)
                    .Replace(
                        "BREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"",
                        $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profile}\"",
                        StringComparison.Ordinal
                    );
                File.WriteAllText(path, text);
                Assert.Throws<InvalidOperationException>(() =>
                    ReadTestDatabaseSettings.FromSources(
                        null,
                        null,
                        path,
                        ReadFixtureProfiles.BaselineId
                    )
                );
            }
        );
    }

    private static void WithProcessSettings(string profile, Action assertion)
    {
        var cursor = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            cursor is not null
            && !File.Exists(Path.Combine(cursor.FullName, "server/BrewBotApp.slnx"))
        )
        {
            cursor = cursor.Parent;
        }
        var root =
            cursor?.FullName ?? throw new InvalidOperationException("Repository root missing.");
        var directory = Path.Combine(
            root,
            ".artifacts/read-fixture-profiles/codex-environment",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, ".env.get-tests.local");
        File.WriteAllText(
            file,
            "BREWBOT_TEST_READ_CONNECTION=\"Host=synthetic;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=synthetic\"\nBREWBOT_TEST_READ_GENERATION=\"0123456789abcdef0123456789abcdef\"\nBREWBOT_TEST_READ_DATABASE_OID=\"11\"\nBREWBOT_TEST_READ_ROLE_OID=\"22\"\nBREWBOT_TEST_READ_SERVER_IDENTITY=\"1234\"\nBREWBOT_TEST_READ_NONCE=\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"\nBREWBOT_TEST_READ_FIXTURE_PROFILE=\"brew-plan-v1\"\n"
        );
        var values = new Dictionary<string, string>
        {
            ["BREWBOT_TEST_READ_CONNECTION"] =
                "Host=synthetic;Database=bbget_0123456789abcdef0123456789abcdef;Username=bbgetr_0123456789abcdef0123456789abcdef;Password=synthetic",
            ["BREWBOT_TEST_READ_GENERATION"] = "0123456789abcdef0123456789abcdef",
            ["BREWBOT_TEST_READ_FIXTURE_PROFILE"] = profile,
            ["BREWBOT_TEST_READ_ENV_FILE"] = file,
        };
        var previous = values.Keys.ToDictionary(key => key, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var value in values)
            {
                Environment.SetEnvironmentVariable(
                    value.Key,
                    value.Value,
                    EnvironmentVariableTarget.Process
                );
            }
            assertion();
        }
        finally
        {
            foreach (var value in previous)
            {
                Environment.SetEnvironmentVariable(
                    value.Key,
                    value.Value,
                    EnvironmentVariableTarget.Process
                );
            }
            File.Delete(file);
            Directory.Delete(directory);
        }
    }
}
