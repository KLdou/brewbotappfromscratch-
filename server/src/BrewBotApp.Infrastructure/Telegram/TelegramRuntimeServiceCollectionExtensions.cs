using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        TelegramRuntimeServiceCollectionExtensions.ValidateCoreConflicts(services);
        TelegramRuntimeServiceCollectionExtensions.RegisterCoreRuntime(
            services,
            botKey,
            webhookSecretBytes,
            botToken
        );
        return services;
    }

    public static IServiceCollection AddTelegramRuntime(
        this IServiceCollection services,
        string botToken,
        string webhookSecret,
        TelegramOrdinaryTextSettings ordinaryTextSettings
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(ordinaryTextSettings);

        var botKey = TelegramRuntimeConfiguration.DeriveBotKey(botToken, nameof(botToken));
        var webhookSecretBytes = TelegramRuntimeConfiguration.ValidateAndEncodeWebhookSecret(
            webhookSecret,
            nameof(webhookSecret)
        );
        var budgets = new TelegramOrdinaryTextBudgets(
            ordinaryTextSettings.MaxModelSteps,
            ordinaryTextSettings.MaxToolCalls,
            ordinaryTextSettings.TurnTokenBudget,
            ordinaryTextSettings.DailyTokenLimit
        );

        TelegramRuntimeServiceCollectionExtensions.ValidateCoreConflicts(services);
        TelegramRuntimeServiceCollectionExtensions.ValidateOrdinaryTextPreconditions(services);

        TelegramRuntimeServiceCollectionExtensions.RegisterCoreRuntime(
            services,
            botKey,
            webhookSecretBytes,
            botToken
        );
        services.TryAddScoped<IAiQuotaReservationStore, AiQuotaReservationStore>();
        services.TryAddScoped<
            ITelegramOrdinaryTextCandidateReader,
            TelegramDispatchCandidateReader
        >();
        services.AddSingleton(sp => new TelegramPrivateOrdinaryTextProcessor(
            sp.GetRequiredService<IServiceScopeFactory>(),
            budgets
        ));
        services.AddSingleton<ITelegramOrdinaryTextRuntime>(sp => new TelegramOrdinaryTextRuntime(
            botKey,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<TelegramPrivateOrdinaryTextProcessor>(),
            sp.GetRequiredService<TimeProvider>()
        ));
        return services;
    }

    private static void ValidateCoreConflicts(IServiceCollection services)
    {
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
    }

    private static void ValidateOrdinaryTextPreconditions(IServiceCollection services)
    {
        if (
            services.Any(d =>
                d.ServiceType == typeof(ITelegramOrdinaryTextRuntime)
                || d.ServiceType == typeof(TelegramOrdinaryTextRuntime)
                || d.ServiceType == typeof(TelegramPrivateOrdinaryTextProcessor)
                || d.ServiceType == typeof(ITelegramOrdinaryTextCandidateReader)
            )
        )
        {
            throw new InvalidOperationException(
                "Telegram ordinary text runtime is already registered or conflicts with existing registrations on this service collection."
            );
        }

        if (
            !services.Any(d =>
                d.ServiceType == typeof(IInventoryTextTurnModel) && !d.IsKeyedService
            )
        )
        {
            throw new InvalidOperationException(
                "IInventoryTextTurnModel must be registered before enabling ordinary private Telegram text dispatch."
            );
        }

        if (
            !services.Any(d =>
                d.ServiceType == typeof(IInventoryDomainDiscoveryModel) && !d.IsKeyedService
            )
        )
        {
            throw new InvalidOperationException(
                "IInventoryDomainDiscoveryModel must be registered before enabling ordinary private Telegram text dispatch."
            );
        }
    }

    private static void RegisterCoreRuntime(
        IServiceCollection services,
        string botKey,
        byte[] webhookSecretBytes,
        string botToken
    )
    {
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
    }
}
