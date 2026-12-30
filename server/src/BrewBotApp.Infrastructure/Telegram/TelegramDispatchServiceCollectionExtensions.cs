using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Explicit opt-in registration for bounded Telegram dispatch recovery over existing slash read
/// scopes and a caller-provided <see cref="ITelegramPlainTextSender"/>.
/// </summary>
internal static class TelegramDispatchServiceCollectionExtensions
{
    public static IServiceCollection AddTelegramDispatch(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var hasSlashScopes =
            services.Any(d => d.ServiceType == typeof(TelegramSlashReadActorContext))
            && services.Any(d => d.ServiceType == typeof(IApplicationActorContext))
            && services.Any(d => d.ServiceType == typeof(TelegramPrivateSlashProcessor))
            && services.Any(d => d.ServiceType == typeof(ITelegramReplyDeliveryStore));
        if (!hasSlashScopes)
        {
            throw new InvalidOperationException(
                "Telegram slash read scopes must be registered via AddTelegramSlashReads() before calling AddTelegramDispatch()."
            );
        }

        var senderDescriptor = services.LastOrDefault(d =>
            d.ServiceType == typeof(ITelegramPlainTextSender)
        );
        if (senderDescriptor is null)
        {
            throw new InvalidOperationException(
                "An ITelegramPlainTextSender must be explicitly registered before calling AddTelegramDispatch(); no transport is registered automatically."
            );
        }

        if (senderDescriptor.Lifetime == ServiceLifetime.Scoped)
        {
            throw new InvalidOperationException(
                "ITelegramPlainTextSender must not be registered with a scoped lifetime for TelegramDispatch."
            );
        }

        services.TryAddScoped<ITelegramDispatchCandidateReader, TelegramDispatchCandidateReader>();
        services.TryAddSingleton<TelegramReplyDeliveryWorker>();
        services.TryAddSingleton<TelegramDispatchPassRunner>();
        return services;
    }
}
