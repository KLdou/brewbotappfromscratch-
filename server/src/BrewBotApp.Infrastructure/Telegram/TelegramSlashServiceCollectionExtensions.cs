using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Opt-in registration for read-only Telegram slash execution on a dedicated service collection.
/// </summary>
internal static class TelegramSlashServiceCollectionExtensions
{
    public static IServiceCollection AddTelegramSlashReads(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (
            services.Any(descriptor =>
                descriptor.ServiceType == typeof(IApplicationActorContext)
                || descriptor.ServiceType == typeof(TelegramSlashReadActorContext)
            )
        )
        {
            throw new InvalidOperationException(
                "IApplicationActorContext is already registered. Configure Telegram slash reads on a dedicated service collection without a preconfigured actor context."
            );
        }

        services.AddScoped<TelegramSlashReadActorContext>();
        services.AddScoped<IApplicationActorContext>(sp =>
            sp.GetRequiredService<TelegramSlashReadActorContext>()
        );
        services.TryAddScoped<ITelegramInboxReceiver, TelegramInboxReceiver>();
        services.TryAddScoped<ITelegramInboxClaimRepository, TelegramInboxClaimRepository>();
        services.TryAddScoped<ITelegramInboxBindRepository, TelegramInboxBindRepository>();
        services.TryAddScoped<ITelegramInboxBoundReader, TelegramInboxBoundReader>();
        services.TryAddScoped<
            ITelegramConversationAppendRepository,
            TelegramConversationAppendRepository
        >();
        services.TryAddScoped<ITelegramSlashReplyStagingStore, TelegramSlashReplyStagingStore>();
        services.TryAddScoped<ITelegramReplyDeliveryStore, TelegramReplyDeliveryStore>();
        services.TryAddScoped<ITelegramIdentityResolver, TelegramIdentityReadRepository>();
        services.TryAddScoped<IBrewDayReadHandler, BrewDayReadHandler>();
        services.TryAddScoped<IBrewDaySlashRouter>(sp =>
        {
            var brewDayReadHandler = sp.GetRequiredService<IBrewDayReadHandler>();
            var inventoryTurnHandler = new InventoryTextTurnHandler(
                sp.GetRequiredService<IApplicationActorContext>(),
                sp.GetRequiredService<IInventoryToolBinder>(),
                sp.GetRequiredService<IInventoryToolAdapter>(),
                sp.GetRequiredService<ICanonicalIngredientQueries>(),
                TelegramSlashDisabledTurnModel.Instance
            );
            return new BrewDaySlashRouter(brewDayReadHandler, inventoryTurnHandler);
        });
        services.TryAddScoped<ITelegramSlashDispatcher, TelegramSlashDispatcher>();
        services.TryAddSingleton<TelegramSlashExecutor>();
        services.TryAddSingleton<TelegramPrivateSlashProcessor>();
        services.TryAddSingleton<TelegramPrivateTextUpdateReceiver>();
        return services;
    }
}
