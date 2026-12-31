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

    private const string aiEnabledEnvVar = "BREWBOT_TELEGRAM_AI_ENABLED";
    private const string openAiApiKeyEnvVar = "BREWBOT_OPENAI_API_KEY";
    private const string openAiModelEnvVar = "BREWBOT_OPENAI_MODEL";
    private const string aiTurnTokensEnvVar = "BREWBOT_TELEGRAM_AI_TURN_TOKENS";
    private const string aiDailyTokensEnvVar = "BREWBOT_TELEGRAM_AI_DAILY_TOKENS";
    private const string validOpenAiApiKey = "sk-synthetic_test_key_01.AB~cd+ef/gh=";
    private const string validOpenAiModel = "gpt-5.4-mini";

    private static Dictionary<string, string?> CreateValidAiEnv()
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        env[TelegramHostConfigurationTests.aiEnabledEnvVar] = "true";
        env[TelegramHostConfigurationTests.openAiApiKeyEnvVar] =
            TelegramHostConfigurationTests.validOpenAiApiKey;
        env[TelegramHostConfigurationTests.openAiModelEnvVar] =
            TelegramHostConfigurationTests.validOpenAiModel;
        env[TelegramHostConfigurationTests.aiTurnTokensEnvVar] = "4000";
        env[TelegramHostConfigurationTests.aiDailyTokensEnvVar] = "50000";
        return env;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public void Parse_disabled_ai_succeeds_without_reading_provider_secrets_or_budgets(
        string? aiEnabledValue
    )
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        if (aiEnabledValue is not null)
        {
            env[TelegramHostConfigurationTests.aiEnabledEnvVar] = aiEnabledValue;
        }

        env[TelegramHostConfigurationTests.openAiApiKeyEnvVar] =
            TelegramHostConfigurationTests.secretSentinel;
        env[TelegramHostConfigurationTests.openAiModelEnvVar] = "bad model sentinel";
        env[TelegramHostConfigurationTests.aiTurnTokensEnvVar] = "not-a-number";
        env[TelegramHostConfigurationTests.aiDailyTokensEnvVar] = "-1";

        var readKeys = new List<string>();
        var result = TelegramHostConfigParser.Parse(key =>
        {
            readKeys.Add(key);
            return env.GetValueOrDefault(key);
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Settings);
        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiApiKeyEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiModelEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiTurnTokensEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiDailyTokensEnvVar, readKeys);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("TRUE")]
    [InlineData("FALSE")]
    [InlineData(" true ")]
    [InlineData(" false ")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("true\n")]
    [InlineData("SENTINEL_DO_NOT_LEAK_9f8e7d6c")]
    public void Parse_fails_sanitized_on_invalid_ai_enabled_without_reading_ai_secrets(
        string aiEnabledValue
    )
    {
        var env = TelegramHostConfigurationTests.CreateValidAiEnv();
        env[TelegramHostConfigurationTests.aiEnabledEnvVar] = aiEnabledValue;

        var readKeys = new List<string>();
        var result = TelegramHostConfigParser.Parse(key =>
        {
            readKeys.Add(key);
            return env.GetValueOrDefault(key);
        });

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        if (!string.IsNullOrWhiteSpace(aiEnabledValue))
        {
            Assert.DoesNotContain(aiEnabledValue, result.Diagnostic, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiApiKeyEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiModelEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiTurnTokensEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiDailyTokensEnvVar, readKeys);
    }

    [Fact]
    public void Parse_invalid_base_config_does_not_read_ai_enabled_or_secrets()
    {
        var env = TelegramHostConfigurationTests.CreateValidAiEnv();
        env[TelegramHostConfigParser.BotTokenEnvVar] = "invalid";

        var readKeys = new List<string>();
        var result = TelegramHostConfigParser.Parse(key =>
        {
            readKeys.Add(key);
            return env.GetValueOrDefault(key);
        });

        Assert.False(result.IsSuccess);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiEnabledEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiApiKeyEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.openAiModelEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiTurnTokensEnvVar, readKeys);
        Assert.DoesNotContain(TelegramHostConfigurationTests.aiDailyTokensEnvVar, readKeys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_enabled_ai_fails_sanitized_on_missing_or_blank_api_key(string? apiKey)
    {
        var env = TelegramHostConfigurationTests.CreateValidAiEnv();
        env[TelegramHostConfigurationTests.openAiApiKeyEnvVar] = apiKey;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiModel,
            result.Diagnostic,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_enabled_ai_fails_sanitized_on_missing_or_blank_model(string? model)
    {
        var env = TelegramHostConfigurationTests.CreateValidAiEnv();
        env[TelegramHostConfigurationTests.openAiModelEnvVar] = model;

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.False(result.IsSuccess);
        Assert.Null(result.Settings);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiApiKey,
            result.Diagnostic,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("00")]
    [InlineData("0100")]
    [InlineData("-1")]
    [InlineData("+100")]
    [InlineData(" 100")]
    [InlineData("100 ")]
    [InlineData("100\n")]
    [InlineData("100.0")]
    [InlineData("1_000")]
    [InlineData("1,000")]
    [InlineData("\u0661\u0660\u0660")]
    [InlineData("2147483648")]
    [InlineData("SENTINEL_DO_NOT_LEAK_9f8e7d6c")]
    public void Parse_enabled_ai_fails_sanitized_on_invalid_budgets(string? invalidBudget)
    {
        foreach (
            var targetVar in new[]
            {
                TelegramHostConfigurationTests.aiTurnTokensEnvVar,
                TelegramHostConfigurationTests.aiDailyTokensEnvVar,
            }
        )
        {
            var env = TelegramHostConfigurationTests.CreateValidAiEnv();
            env[targetVar] = invalidBudget;

            var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

            Assert.False(result.IsSuccess);
            Assert.Null(result.Settings);
            Assert.NotEqual(0, result.ExitCode);
            Assert.False(string.IsNullOrWhiteSpace(result.Diagnostic));
            if (!string.IsNullOrWhiteSpace(invalidBudget))
            {
                Assert.DoesNotContain(
                    invalidBudget.Trim(),
                    result.Diagnostic,
                    StringComparison.Ordinal
                );
            }

            Assert.DoesNotContain(
                TelegramHostConfigurationTests.validOpenAiApiKey,
                result.Diagnostic,
                StringComparison.Ordinal
            );
        }
    }

    [Fact]
    public async Task Parse_and_BuildProductionApp_enabled_ai_registers_models_ordinary_runtime_and_two_workers_with_redaction()
    {
        var env = TelegramHostConfigurationTests.CreateValidAiEnv();
        env[TelegramHostConfigurationTests.aiTurnTokensEnvVar] = "1";
        env[TelegramHostConfigurationTests.aiDailyTokensEnvVar] = "2147483647";

        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Settings);
        Assert.NotNull(result.Settings.Ai);
        Assert.Equal(1, result.Settings.Ai.TurnTokenBudget);
        Assert.Equal(2147483647, result.Settings.Ai.DailyTokenLimit);

        var aiSettingsText = result.Settings.Ai.ToString();
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiApiKey,
            aiSettingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiModel,
            aiSettingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("2147483647", aiSettingsText, StringComparison.Ordinal);

        var settingsText = result.Settings.ToString();
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiApiKey,
            settingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiModel,
            settingsText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("2147483647", settingsText, StringComparison.Ordinal);

        var parseResultText = result.ToString();
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiApiKey,
            parseResultText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.validOpenAiModel,
            parseResultText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("2147483647", parseResultText, StringComparison.Ordinal);

        Assert.Equal(1024, TelegramHostBuilder.MaxAiCompletionTokens);
        Assert.Equal(TimeSpan.FromSeconds(15), TelegramHostBuilder.AiRequestTimeout);
        Assert.Equal(5, TelegramHostBuilder.MaxAiModelSteps);
        Assert.Equal(3, TelegramHostBuilder.MaxAiToolCalls);

        await using var app = TelegramHostBuilder.BuildProductionApp(result.Settings);

        Assert.True(app.Environment.IsProduction());
        Assert.Empty(app.Services.GetServices<ILoggerProvider>());
        Assert.Empty(app.Configuration.AsEnumerable());
        Assert.Same(TimeProvider.System, app.Services.GetRequiredService<TimeProvider>());
        Assert.NotNull(app.Services.GetRequiredService<ITelegramRuntime>());
        Assert.NotNull(app.Services.GetRequiredService<ITelegramOrdinaryTextRuntime>());
        Assert.NotNull(
            app.Services.GetRequiredService<BrewBotApp.Application.Communication.Turns.IInventoryDomainDiscoveryModel>()
        );
        Assert.NotNull(
            app.Services.GetRequiredService<BrewBotApp.Application.Communication.Turns.IInventoryTextTurnModel>()
        );

        var dispatchWorkers = app
            .Services.GetServices<IHostedService>()
            .Where(service => service is TelegramDispatchWorker or TelegramOrdinaryDispatchWorker)
            .ToArray();
        Assert.Equal(2, dispatchWorkers.Length);
        Assert.Single(dispatchWorkers, service => service is TelegramDispatchWorker);
        Assert.Single(dispatchWorkers, service => service is TelegramOrdinaryDispatchWorker);
    }

    [Fact]
    public async Task BuildProductionApp_default_slash_only_registers_no_models_and_one_worker()
    {
        var env = TelegramHostConfigurationTests.CreateValidEnv();
        var result = TelegramHostConfigParser.Parse(key => env.GetValueOrDefault(key));
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Settings);
        Assert.Null(result.Settings.Ai);

        await using var app = TelegramHostBuilder.BuildProductionApp(result.Settings);

        Assert.NotNull(app.Services.GetRequiredService<ITelegramRuntime>());
        Assert.Null(app.Services.GetService<ITelegramOrdinaryTextRuntime>());
        Assert.Null(
            app.Services.GetService<BrewBotApp.Application.Communication.Turns.IInventoryDomainDiscoveryModel>()
        );
        Assert.Null(
            app.Services.GetService<BrewBotApp.Application.Communication.Turns.IInventoryTextTurnModel>()
        );
        var dispatchWorkers = app
            .Services.GetServices<IHostedService>()
            .Where(service => service is TelegramDispatchWorker or TelegramOrdinaryDispatchWorker)
            .ToArray();
        Assert.Single(dispatchWorkers);
        Assert.IsType<TelegramDispatchWorker>(dispatchWorkers[0]);
    }

    [Fact]
    public async Task BuildProductionApp_enabled_ai_with_invalid_key_or_model_syntax_fails_sanitized_before_start()
    {
        var badKeyEnv = TelegramHostConfigurationTests.CreateValidAiEnv();
        badKeyEnv[TelegramHostConfigurationTests.openAiApiKeyEnvVar] =
            $"bad key {TelegramHostConfigurationTests.secretSentinel}";

        var parseKey = TelegramHostConfigParser.Parse(key => badKeyEnv.GetValueOrDefault(key));
        Assert.True(parseKey.IsSuccess);
        Assert.NotNull(parseKey.Settings);

        Exception? keyException = null;
        try
        {
            await using var app = TelegramHostBuilder.BuildProductionApp(parseKey.Settings);
        }
        catch (Exception ex)
        {
            keyException = ex;
        }

        Assert.NotNull(keyException);
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            keyException.Message,
            StringComparison.Ordinal
        );

        var badModelEnv = TelegramHostConfigurationTests.CreateValidAiEnv();
        badModelEnv[TelegramHostConfigurationTests.openAiModelEnvVar] =
            $"bad/model {TelegramHostConfigurationTests.secretSentinel}";

        var parseModel = TelegramHostConfigParser.Parse(key => badModelEnv.GetValueOrDefault(key));
        Assert.True(parseModel.IsSuccess);
        Assert.NotNull(parseModel.Settings);

        Exception? modelException = null;
        try
        {
            await using var app = TelegramHostBuilder.BuildProductionApp(parseModel.Settings);
        }
        catch (Exception ex)
        {
            modelException = ex;
        }

        Assert.NotNull(modelException);
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            modelException.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task RunAsync_enabled_ai_with_invalid_key_or_model_syntax_fails_sanitized_before_start()
    {
        var badKeyEnv = TelegramHostConfigurationTests.CreateValidAiEnv();
        badKeyEnv[TelegramHostConfigurationTests.openAiApiKeyEnvVar] =
            $"bad key {TelegramHostConfigurationTests.secretSentinel}";

        using var keyError = new StringWriter();
        var keyExit = await Program.RunAsync(key => badKeyEnv.GetValueOrDefault(key), keyError);
        Assert.NotEqual(0, keyExit);
        Assert.Equal(TelegramHostConfigParser.StartupFailedDiagnostic, keyError.ToString().Trim());
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            keyError.ToString(),
            StringComparison.Ordinal
        );

        var badModelEnv = TelegramHostConfigurationTests.CreateValidAiEnv();
        badModelEnv[TelegramHostConfigurationTests.openAiModelEnvVar] =
            $"bad/model {TelegramHostConfigurationTests.secretSentinel}";

        using var modelError = new StringWriter();
        var modelExit = await Program.RunAsync(
            key => badModelEnv.GetValueOrDefault(key),
            modelError
        );
        Assert.NotEqual(0, modelExit);
        Assert.Equal(
            TelegramHostConfigParser.StartupFailedDiagnostic,
            modelError.ToString().Trim()
        );
        Assert.DoesNotContain(
            TelegramHostConfigurationTests.secretSentinel,
            modelError.ToString(),
            StringComparison.Ordinal
        );
    }
}
