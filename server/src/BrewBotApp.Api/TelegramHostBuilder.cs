using System.Net;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Ai;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Api;

internal static class TelegramHostBuilder
{
    internal const int MaxAiCompletionTokens = 1024;
    internal const int MaxAiModelSteps = 5;
    internal const int MaxAiToolCalls = 3;
    internal static readonly TimeSpan AiRequestTimeout = TimeSpan.FromSeconds(15);

    internal static WebApplication BuildProductionApp(TelegramHostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return TelegramHostBuilder.BuildApp(
            settings.Port,
            services =>
            {
                services.AddBrewBotPersistence(settings.RuntimeConnectionString);
                services.AddBrewBotApplication();
                if (settings.Ai is not null)
                {
                    services.AddChatCompletionModels(
                        settings.Ai.OpenAiApiKey,
                        settings.Ai.OpenAiModel,
                        TelegramHostBuilder.MaxAiCompletionTokens,
                        TelegramHostBuilder.AiRequestTimeout
                    );
                    services.AddTelegramRuntime(
                        settings.BotToken,
                        settings.WebhookSecret,
                        new TelegramOrdinaryTextSettings(
                            TelegramHostBuilder.MaxAiModelSteps,
                            TelegramHostBuilder.MaxAiToolCalls,
                            settings.Ai.TurnTokenBudget,
                            settings.Ai.DailyTokenLimit
                        )
                    );
                }
                else
                {
                    services.AddTelegramRuntime(settings.BotToken, settings.WebhookSecret);
                }
            },
            TimeProvider.System,
            new SanitizedConsoleDispatchStatusReporter(Console.Error),
            useEphemeralLoopback: false
        );
    }

    internal static WebApplication BuildApp(
        int port,
        Action<IServiceCollection> configureRuntime,
        TimeProvider timeProvider,
        ITelegramDispatchStatusReporter statusReporter,
        bool useEphemeralLoopback = false
    )
    {
        ArgumentNullException.ThrowIfNull(configureRuntime);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(statusReporter);

        var builder = WebApplication.CreateEmptyBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Production, Args = [] }
        );
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });

        builder.Services.Configure<ConsoleLifetimeOptions>(options =>
            options.SuppressStatusMessages = true
        );
        builder.WebHost.UseKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = null;
            options.Listen(IPAddress.Loopback, useEphemeralLoopback ? 0 : port);
        });

        builder.Services.AddRoutingCore();
        configureRuntime(builder.Services);
        builder.Services.TryAddSingleton(timeProvider);
        builder.Services.AddSingleton(statusReporter);
        builder.Services.AddHostedService<TelegramDispatchWorker>();
        if (
            builder.Services.Any(d =>
                !d.IsKeyedService && d.ServiceType == typeof(ITelegramOrdinaryTextRuntime)
            )
        )
        {
            builder.Services.AddHostedService<TelegramOrdinaryDispatchWorker>();
        }

        var app = builder.Build();
        app.Use(
            async (context, next) =>
            {
                try
                {
                    await next(context).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                    when (context.RequestAborted.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    if (!context.Response.HasStarted)
                    {
                        context.Response.Clear();
                        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    }
                }
            }
        );

        app.MapPost(TelegramWebhookEndpoint.Path, TelegramWebhookEndpoint.HandleAsync);
        return app;
    }
}
