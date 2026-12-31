using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Executes verified read-only Telegram slash messages across isolated read, dispatch, and re-read scopes.
/// </summary>
internal sealed class TelegramSlashExecutor
{
    private readonly IServiceScopeFactory scopeFactory;

    public TelegramSlashExecutor(IServiceScopeFactory scopeFactory)
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    }

    public async Task<BrewDaySlashRouteResult?> TryExecuteAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        TelegramInboxBoundMessage? initialBound;
        await using (var initialScope = this.scopeFactory.CreateAsyncScope())
        {
            var boundReader =
                initialScope.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>();
            initialBound = await boundReader.TryReadAsync(botKey, receipt, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramBoundTextValidation.IsUsableBoundMessage(initialBound, receipt))
        {
            return null;
        }

        BrewDaySlashRouteResult? routeResult;
        await using (var executionScope = this.scopeFactory.CreateAsyncScope())
        {
            var actor =
                executionScope.ServiceProvider.GetRequiredService<TelegramSlashReadActorContext>();
            actor.Initialize(initialBound.Message.VerifiedOwnerUserId);

            var dispatcher =
                executionScope.ServiceProvider.GetRequiredService<ITelegramSlashDispatcher>();
            routeResult = await dispatcher.DispatchAsync(
                initialBound.Message with
                {
                    VerifiedBotKey = botKey,
                },
                target,
                inventoryGroupEnabled,
                cancellationToken
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (routeResult is null || routeResult.CorrelationId != initialBound.Message.CorrelationId)
        {
            return null;
        }

        TelegramInboxBoundMessage? recheckedBound;
        await using (var recheckScope = this.scopeFactory.CreateAsyncScope())
        {
            var boundReader =
                recheckScope.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>();
            recheckedBound = await boundReader.TryReadAsync(botKey, receipt, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (
            !TelegramBoundTextValidation.MatchesOriginalBoundMessage(initialBound, recheckedBound)
            || routeResult.CorrelationId != recheckedBound.Message.CorrelationId
        )
        {
            return null;
        }

        return routeResult;
    }
}
