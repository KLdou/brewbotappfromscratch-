using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramReceiptMutationAuthorityException : InvalidOperationException
{
    public TelegramReceiptMutationAuthorityException(string message)
        : base(message) { }
}

internal static class TelegramReceiptMutationPolicy
{
    public const string IdempotencyKeyPrefix = "telegram-receipt:";

    public static string FormatIdempotencyKey(Guid inboxId) => $"{IdempotencyKeyPrefix}{inboxId:N}";

    public static bool HasValidMutationConfiguration(TelegramReceiptPreparationFence? fence) =>
        fence is not null && fence.IsUsable();

    public static bool MatchesMutationRequest(
        TelegramReceiptPreparationFence? fence,
        Guid ownerId,
        string? idempotencyKey
    ) =>
        fence is not null
        && fence.IsUsable()
        && ownerId != Guid.Empty
        && ownerId == fence.BindReceipt.VerifiedOwnerUserId
        && string.Equals(
            idempotencyKey,
            FormatIdempotencyKey(fence.BindReceipt.Fence.InboxId),
            StringComparison.Ordinal
        );

    public static bool MatchesRecheckedMutation(
        TelegramReceiptPreparationFence? fence,
        TelegramInboxBoundMessage? rechecked,
        Guid ownerId,
        string? idempotencyKey
    ) =>
        MatchesMutationRequest(fence, ownerId, idempotencyKey)
        && fence!.MatchesRechecked(rechecked, ownerId, ownerId, fence.ToExpectedIdentity());

    public static bool MatchesPrimaryJournalEntry(
        TelegramReceiptPreparationFence? fence,
        Guid ownerUserId,
        Guid actorId,
        Guid rowUserId,
        string rowBotKey,
        string rowChatKey,
        string? rowThreadKey,
        long rowPrimaryUpdateId,
        long rowTelegramMessageId,
        Guid rowCorrelationId
    ) =>
        fence is not null
        && fence.MatchesPrimaryIdentity(
            ownerUserId,
            actorId,
            rowUserId,
            rowBotKey,
            rowChatKey,
            rowThreadKey,
            rowPrimaryUpdateId,
            rowTelegramMessageId,
            rowCorrelationId
        );

    public static bool TryValidateCanonicalCatalog(
        Guid? canonicalIngredientId,
        string? requestedIngredientKind,
        string originalName,
        string? catalogKind,
        string? catalogName,
        out CommandFailureKind failureKind,
        out string failureField,
        out string? resolvedKind
    )
    {
        if (canonicalIngredientId is null || canonicalIngredientId.Value == Guid.Empty)
        {
            failureKind = CommandFailureKind.NotFound;
            failureField = nameof(PreparedInventoryReceipt.CanonicalIngredientId);
            resolvedKind = null;
            return false;
        }

        if (catalogKind is null || catalogName is null)
        {
            failureKind = CommandFailureKind.NotFound;
            failureField = nameof(PreparedInventoryReceipt.CanonicalIngredientId);
            resolvedKind = null;
            return false;
        }

        if (
            requestedIngredientKind is not null
            && (
                string.IsNullOrWhiteSpace(requestedIngredientKind)
                || !string.Equals(
                    catalogKind,
                    requestedIngredientKind,
                    StringComparison.OrdinalIgnoreCase
                )
            )
        )
        {
            failureKind = CommandFailureKind.Conflict;
            failureField = nameof(PreparedInventoryReceipt.IngredientKind);
            resolvedKind = null;
            return false;
        }

        if (
            string.IsNullOrWhiteSpace(originalName)
            || !string.Equals(catalogName, originalName, StringComparison.OrdinalIgnoreCase)
        )
        {
            failureKind = CommandFailureKind.Conflict;
            failureField = nameof(PreparedInventoryReceipt.OriginalName);
            resolvedKind = null;
            return false;
        }

        failureKind = default;
        failureField = string.Empty;
        resolvedKind = catalogKind;
        return true;
    }
}
