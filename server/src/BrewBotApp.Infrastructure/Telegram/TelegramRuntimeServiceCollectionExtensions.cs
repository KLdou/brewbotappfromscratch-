using BrewBotApp.Application.Common.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Explicit opt-in registration for one dedicated single-bot Telegram runtime root.
/// Call after <see cref="DependencyInjection.AddBrewBotPersistence"/> and
/// <see cref="DependencyInjection.AddBrewBotApplication"/>.
/// </summary>
public static class TelegramRuntimeServiceCollectionExtensions
{
    public static IServiceCollection AddTelegramRuntime(
        this IServiceCollection services,
        string botToken,
        string webhookSecret
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        var botKey = TelegramRuntimeConfiguration.DeriveBotKey(botToken, nameof(botToken));
        var webhookSecretBytes = TelegramRuntimeConfiguration.ValidateAndEncodeWebhookSecret(
            webhookSecret,
            nameof(webhookSecret)
        );

        if (
            services.Any(d =>
                d.ServiceType == typeof(ITelegramRuntime)
                || d.ServiceType == typeof(TelegramRuntime)
            )
        )
        {
            throw new InvalidOperationException(
                "Telegram runtime is already registered on this service collection."
            );
        }

        if (
            services.Any(d =>
                d.ServiceType == typeof(IApplicationActorContext)
                || d.ServiceType == typeof(TelegramSlashReadActorContext)
            )
        )
        {
            throw new InvalidOperationException(
                "IApplicationActorContext is already registered. Configure Telegram runtime on a dedicated service collection without a preconfigured actor context."
            );
        }

        if (
            services.Any(d =>
                d.ServiceType == typeof(ITelegramPlainTextSender)
                || d.ServiceType == typeof(TelegramPlainTextSender)
            )
        )
        {
            throw new InvalidOperationException(
                "ITelegramPlainTextSender is already registered. Configure Telegram runtime on a dedicated service collection without a preconfigured sender."
            );
        }

        services.AddTelegramSlashReads();
        services.AddSingleton<ITelegramPlainTextSender>(_ =>
            TelegramPlainTextSender.Create(
                botKey,
                botToken,
                TelegramRuntimeConfiguration.OutboundSendTimeout
            )
        );
        services.AddTelegramDispatch();
        services.AddSingleton<ITelegramRuntime>(sp => new TelegramRuntime(
            botKey,
            webhookSecretBytes,
            sp.GetRequiredService<TelegramPrivateTextUpdateReceiver>(),
            sp.GetRequiredService<TelegramDispatchPassRunner>()
        ));
        return services;
    }
}
