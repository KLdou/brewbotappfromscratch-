using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Processes a stored Telegram inbox row through claim, bind, private message append, verified read-only slash execution, and optional transactional reply staging.
/// </summary>
internal sealed class TelegramPrivateSlashProcessor
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TelegramSlashExecutor slashExecutor;

    public TelegramPrivateSlashProcessor(
        IServiceScopeFactory scopeFactory,
        TelegramSlashExecutor slashExecutor
    )
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.slashExecutor =
            slashExecutor ?? throw new ArgumentNullException(nameof(slashExecutor));
    }

    public async Task<BrewDaySlashRouteResult?> TryProcessAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var prepared = await TelegramPrivateTextPreparation.TryClaimBindAndAppendAsync(
            this.scopeFactory,
            botKey,
            inboxId,
            leaseDuration,
            cancellationToken
        );
        if (
            prepared is null
            || !TelegramPrivateTextPreparation.CanDispatchAfterAppend(prepared.AppendReceipt)
        )
        {
            return null;
        }

        return await this.slashExecutor.TryExecuteAsync(
            botKey,
            prepared.BindReceipt,
            target,
            inventoryGroupEnabled,
            cancellationToken
        );
    }

    /// <summary>
    /// Processes a stored Telegram inbox row and atomically stages its formatted reply or completes a duplicate update.
    /// Returns <see langword="true"/> only when the staging store confirms the transaction committed; it never sends a message.
    /// </summary>
    public async Task<bool> TryProcessAndStageAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var prepared = await TelegramPrivateTextPreparation.TryClaimBindAndAppendAsync(
            this.scopeFactory,
            botKey,
            inboxId,
            leaseDuration,
            cancellationToken
        );
        if (prepared is null)
        {
            return false;
        }

        if (
            prepared.AppendReceipt.Disposition
            == TelegramConversationAppendDisposition.DuplicateUpdate
        )
        {
            await using var duplicateScope = this.scopeFactory.CreateAsyncScope();
            var duplicateStore =
                duplicateScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            return await duplicateStore.TryCompleteDuplicateAsync(
                botKey,
                prepared.BindReceipt,
                prepared.AppendReceipt,
                cancellationToken
            );
        }

        var routeResult = await this.slashExecutor.TryExecuteAsync(
            botKey,
            prepared.BindReceipt,
            target,
            inventoryGroupEnabled,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        var plainText = TelegramSlashReplyFormatter.TryFormat(inboxId, routeResult);
        if (plainText is null)
        {
            return false;
        }

        await using var stageScope = this.scopeFactory.CreateAsyncScope();
        var stagingStore =
            stageScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        return await stagingStore.TryStageAsync(
            botKey,
            prepared.BindReceipt,
            prepared.AppendReceipt,
            plainText,
            cancellationToken
        );
    }
}
