using BrewBotApp.Application.Communication.Turns;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>
/// Explicit opt-in registration for the single-attempt Chat Completions HTTP model adapter.
/// Does not read configuration, environment variables, or register hosted services.
/// </summary>
public static class ChatCompletionModelServiceCollectionExtensions
{
    public static IServiceCollection AddChatCompletionModels(
        this IServiceCollection services,
        string apiKey,
        string model,
        int maxCompletionTokens,
        TimeSpan timeout
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ChatCompletionHttpConfiguration.Validate(apiKey, model, maxCompletionTokens, timeout);

        if (
            services.Any(d =>
                !d.IsKeyedService
                && (
                    d.ServiceType == typeof(IInventoryDomainDiscoveryModel)
                    || d.ServiceType == typeof(IInventoryTextTurnModel)
                    || d.ServiceType == typeof(ChatCompletionHttpModel)
                )
            )
        )
        {
            throw new InvalidOperationException(
                "Model ports or Chat Completions adapter are already registered on this service collection."
            );
        }

        services.AddSingleton(_ =>
            ChatCompletionHttpModel.Create(apiKey, model, maxCompletionTokens, timeout)
        );
        services.AddSingleton<IInventoryDomainDiscoveryModel>(sp =>
            sp.GetRequiredService<ChatCompletionHttpModel>()
        );
        services.AddSingleton<IInventoryTextTurnModel>(sp =>
            sp.GetRequiredService<ChatCompletionHttpModel>()
        );
        return services;
    }
}
