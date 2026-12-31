using System.Diagnostics;
using BrewBotApp.Api;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramHostConfigurationTests
{
    private const string validBotToken = "424242:synthetic_token-Value_01";
    private const string validWebhookSecret = "Wh_Secret-01_Az9";
    private const string validConnectionString =
        "Host=127.0.0.1;Port=5432;Database=brewbot_runtime_test;Username=brewbot_runtime;Password=synthetic_pwd_sentinel";
    private const string secretSentinel = "SENTINEL_DO_NOT_LEAK_9f8e7d6c";

    private static Dictionary<string, string?> CreateValidEnv() =>
        new(StringComparer.Ordinal)
        {
            [TelegramHostConfigParser.EnabledEnvVar] = "true",
            [TelegramHostConfigParser.BotTokenEnvVar] =
                TelegramHostConfigurationTests.validBotToken,
            [TelegramHostConfigParser.WebhookSecretEnvVar] =
                TelegramHostConfigurationTests.validWebhookSecret,
            [TelegramHostConfigParser.RuntimeConnectionStringEnvVar] =
                TelegramHostConfigurationTests.validConnectionString,
        };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("TRUE")]
    [InlineData(" true ")]
    [InlineData("true\n")]
    public void Parse_fails_closed_when_enabled_flag_is_not_exact_true(string? enabledValue)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.EnabledEnvVar] = enabledValue;
        env[TelegramHostConfigParser.BotTokenEnvVar] =
            TelegramHostConfigurationTests.secretSentinel;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            result.Diagnostic,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-token")]
    [InlineData("0:abcDEF_123")]
    [InlineData("0123:abcDEF_123")]
    [InlineData("-123:abcDEF_123")]
    [InlineData("123:")]
    [InlineData(":abcDEF_123")]
    [InlineData("123:abc:def")]
    [InlineData("123:SENTINEL_DO_NOT_LEAK_9f8e7d6c!bad")]
    [InlineData("123:abc ")]
    [InlineData("999999999999999999999999999:abc")]
    public void Parse_fails_closed_on_invalid_bot_token_without_echoing_value(string? botToken)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.BotTokenEnvVar] = botToken;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        if (!string.IsNullOrEmpty(botToken))
        {
            Assert.DoesNotContain(botToken, result.Diagnostic, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("secret with space")]
    [InlineData("secret/slash")]
    [InlineData("secret\nnewline")]
    [InlineData("secret\u00e9")]
    public void Parse_fails_closed_on_invalid_webhook_secret_without_echoing_value(string? secret)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.WebhookSecretEnvVar] = secret;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        if (!string.IsNullOrEmpty(secret))
        {
            Assert.DoesNotContain(secret, result.Diagnostic, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Parse_fails_closed_when_webhook_secret_exceeds_256_chars()
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        var tooLong = new string('a', 257);
        env[TelegramHostConfigParser.WebhookSecretEnvVar] = tooLong;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(tooLong, result.Diagnostic!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-connection-string")]
    [InlineData("Host=127.0.0.1")]
    [InlineData("Host=127.0.0.1;Database=brewbot")]
    [InlineData("Host=;Database=brewbot;Username=runtime")]
    [InlineData("Host=127.0.0.1;Database=;Username=runtime")]
    [InlineData("Host=127.0.0.1;Database=brewbot;Username=")]
    [InlineData("Host=127.0.0.1;Database=brewbot;Username=runtime;Port=0")]
    [InlineData("Host=127.0.0.1;Database=brewbot;Username=runtime;Port=65536")]
    [InlineData("Host=127.0.0.1;Database=brewbot;Username=runtime;Port=abc")]
    [InlineData("Host=127.0.0.1;Database=brewbot;Username=runtime\0")]
    [InlineData("Host=\"unterminated_SENTINEL_DO_NOT_LEAK_9f8e7d6c")]
    [InlineData("postgresql://user:SENTINEL_DO_NOT_LEAK_9f8e7d6c@127.0.0.1/db")]
    public void Parse_fails_closed_on_invalid_connection_string_without_echoing_value(
        string? connectionString
    )
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.RuntimeConnectionStringEnvVar] = connectionString;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            result.Diagnostic,
            StringComparison.Ordinal
        );
        if (!string.IsNullOrEmpty(connectionString))
        {
            Assert.DoesNotContain(connectionString, result.Diagnostic, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("65536")]
    [InlineData("abc")]
    [InlineData("+5081")]
    [InlineData(" 5081 ")]
    [InlineData("5081.0")]
    [InlineData("05081")]
    public void Parse_fails_closed_on_invalid_port_without_echoing_value(string port)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.PortEnvVar] = port;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        if (!string.IsNullOrWhiteSpace(port))
        {
            Assert.DoesNotContain(port.Trim(), result.Diagnostic, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Parse_accepts_valid_minimal_env_with_default_port_and_redacts_ToString()
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.ExitCode);
        Assert.Null(result.Diagnostic);
        Assert.NotNull(result.Settings);
        Assert.Equal(TelegramHostConfigParser.DefaultPort, result.Settings.Port);
        Assert.Equal(TelegramHostConfigurationTests.validBotToken, result.Settings.BotToken);
        Assert.Equal(
            TelegramHostConfigurationTests.validWebhookSecret,
            result.Settings.WebhookSecret
        );
        Assert.Equal(
            TelegramHostConfigurationTests.validConnectionString,
            result.Settings.RuntimeConnectionString
        );

        var settingsText = result.Settings.ToString();
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validBotToken,
            settingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validWebhookSecret,
            settingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("synthetic_pwd_sentinel", settingsText, StringComparison.Ordinal);

        var resultText = result.ToString();
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validBotToken,
            resultText,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("5081", 5081)]
    [InlineData("65535", 65535)]
    public void Parse_accepts_valid_explicit_ports(string rawPort, int expectedPort)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.PortEnvVar] = rawPort;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Settings);
        Assert.Equal(expectedPort, result.Settings.Port);
    }

    [Theory]
    [InlineData(
        "Host=127.0.0.1;Database=brewbot_runtime_test;Username=brewbot_runtime;UnknownKeyword=SENTINEL_DO_NOT_LEAK_9f8e7d6c"
    )]
    [InlineData(
        "Host=127.0.0.1;Database=brewbot_runtime_test;Username=brewbot_runtime;Pooling=SENTINEL_DO_NOT_LEAK_9f8e7d6c"
    )]
    [InlineData(
        "Host=127.0.0.1;Database=brewbot_runtime_test;Username=brewbot_runtime;BadKey_SENTINEL_DO_NOT_LEAK_9f8e7d6c=true"
    )]
    [InlineData(
        "Host=127.0.0.1;Database=brewbot_runtime_test;Username=brewbot_runtime;Command Timeout=SENTINEL_DO_NOT_LEAK_9f8e7d6c"
    )]
    [InlineData("Host=127.0.0.1;Server=;Database=brewbot_runtime_test;Username=brewbot_runtime")]
    public void Parse_fails_closed_on_invalid_provider_connection_string_syntax_without_leaking(
        string connectionString
    )
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.RuntimeConnectionStringEnvVar] = connectionString;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(TelegramHostConfigParser.InvalidConnectionStringDiagnostic, result.Diagnostic);
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            result.Diagnostic,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(connectionString, result.Diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        "Host=127.0.0.1;Port=5432;Database=brewbot_runtime_test;Username=brewbot_runtime;Password=synthetic_pwd_sentinel;Pooling=true;Command Timeout=30;Timeout=15;SSL Mode=Disable;Application Name=brewbot"
    )]
    [InlineData(
        "Server=127.0.0.1;Database=brewbot_runtime_test;User Id=brewbot_runtime;Pooling=false"
    )]
    [InlineData(
        "Server=127.0.0.1;Database=brewbot_runtime_test;UID=brewbot_runtime;Maximum Pool Size=5"
    )]
    [InlineData(
        "Host=127.0.0.1;Database=brewbot_runtime_test;User Name=brewbot_runtime;Minimum Pool Size=0"
    )]
    public void Parse_accepts_valid_provider_options_and_supported_aliases(string connectionString)
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.RuntimeConnectionStringEnvVar] = connectionString;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.ExitCode);
        Assert.Null(result.Diagnostic);
        Assert.NotNull(result.Settings);
    }

    [Fact]
    public void Parse_accepts_server_and_user_id_connection_string_keywords()
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigParser.RuntimeConnectionStringEnvVar] =
            "Server=127.0.0.1;Database=brewbot_runtime_test;User ID=brewbot_runtime";

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Settings);
    }

    [Fact]
    public async Task RunAsync_returns_nonzero_and_constant_diagnostic_when_disabled_or_invalid()
    {
        using var disabledError = new StringWriter();
        var disabledExit = await Program.RunAsync(_ => null, disabledError);
        Assert.NotEqual(0, disabledExit);
        Assert.Equal(TelegramHostConfigParser.DisabledDiagnostic, disabledError.ToString().Trim());

        var invalidEnv = TelegramHostConfigurationTests.CreateValidEnv();
        invalidEnv[TelegramHostConfigParser.BotTokenEnvVar] =
            TelegramHostConfigurationTests.secretSentinel;
        using var invalidError = new StringWriter();
        var invalidExit = await Program.RunAsync(
            key => invalidEnv.GetValueOrDefault(key),
            invalidError
        );
        Assert.NotEqual(0, invalidExit);
        var invalidText = invalidError.ToString().Trim();
        Assert.Equal(TelegramHostConfigParser.InvalidBotTokenDiagnostic, invalidText);
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            invalidText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validWebhookSecret,
            invalidText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("synthetic_pwd_sentinel", invalidText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Executable_fails_closed_in_isolated_process_even_with_conflicting_host_env()
    {
        var apiAssemblyPath = typeof(Program).Assembly.Location;
        Assert.True(File.Exists(apiAssemblyPath));

        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"\"{apiAssemblyPath}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.Environment[TelegramHostConfigParser.EnabledEnvVar] = "true";
        psi.Environment[TelegramHostConfigParser.BotTokenEnvVar] =
            TelegramHostConfigurationTests.secretSentinel;
        psi.Environment[TelegramHostConfigParser.WebhookSecretEnvVar] =
            TelegramHostConfigurationTests.validWebhookSecret;
        psi.Environment[TelegramHostConfigParser.RuntimeConnectionStringEnvVar] =
            TelegramHostConfigurationTests.validConnectionString;
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        psi.Environment["DOTNET_ENVIRONMENT"] = "Development";
        psi.Environment["ASPNETCORE_URLS"] = "http://0.0.0.0:9999";
        psi.Environment["Kestrel__Endpoints__Http__Url"] = "http://*:9998";

        using var process = Process.Start(psi);
        Assert.NotNull(process);
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await process.WaitForExitAsync(cts.Token);
        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        Assert.NotEqual(0, process.ExitCode);
        Assert.Equal(string.Empty, stdout);
        Assert.Equal(TelegramHostConfigParser.InvalidBotTokenDiagnostic, stderr.Trim());
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            stderr,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validWebhookSecret,
            stderr,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("synthetic_pwd_sentinel", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("Development", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("9999", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("9998", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildProductionApp_composes_production_host_without_starting_or_logging()
    {
        var settings = new TelegramHostSettings(
            TelegramHostConfigurationTests.validBotToken,
            TelegramHostConfigurationTests.validWebhookSecret,
            TelegramHostConfigurationTests.validConnectionString,
            TelegramHostConfigParser.DefaultPort
        );

        await using var app = TelegramHostBuilder.BuildProductionApp(settings);

        Assert.True(app.Environment.IsProduction());
        Assert.Empty(app.Services.GetServices<ILoggerProvider>());
        Assert.Empty(app.Configuration.AsEnumerable());
        Assert.NotNull(app.Services.GetRequiredService<ITelegramRuntime>());
        var hostedServices = app.Services.GetServices<IHostedService>().ToArray();
        Assert.Contains(hostedServices, service => service is TelegramDispatchWorker);
    }

    [Fact]
    public void SanitizedConsoleDispatchStatusReporter_writes_constant_messages_only()
    {
        using var writer = new StringWriter();
        var reporter = new SanitizedConsoleDispatchStatusReporter(writer);

        reporter.ReportFailure(TelegramDispatchFailureKind.Degraded);
        reporter.ReportFailure(TelegramDispatchFailureKind.Busy);
        reporter.ReportFailure(TelegramDispatchFailureKind.UnknownOutcome);
        reporter.ReportFailure(TelegramDispatchFailureKind.Error);

        var lines = writer
            .ToString()
            .Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            );
        Assert.Equal(4, lines.Length);
        Assert.Distinct(lines);
        Assert.All(
            lines,
            line => Assert.StartsWith("Telegram dispatch", line, StringComparison.Ordinal)
        );
    }
}
