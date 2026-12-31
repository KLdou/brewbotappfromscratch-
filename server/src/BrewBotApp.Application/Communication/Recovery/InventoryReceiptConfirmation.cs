using System.Globalization;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Communication.Recovery;

/// <summary>
/// Formats a pending acknowledgement for the narrow private receipt flow.
/// The caller still validates the trusted route and owner before staging the acknowledgement.
/// </summary>
public static class InventoryReceiptConfirmation
{
    public static string? TryFormat(
        Guid expectedInboxId,
        string? originalText,
        InventoryReceiptRecoveryResult? result
    )
    {
        if (
            expectedInboxId == Guid.Empty
            || result is null
            || result.CorrelationId != expectedInboxId
            || result.EntryId is not { } entryId
            || entryId == Guid.Empty
            || result.Outcome != InventoryReceiptRecoveryOutcome.ReadyForOutbox
            || result.DeliveredInThisCall
            || result.DeliveryAlreadyCompleted
            || result.CommandError is not null
            || result.PreparedArguments is not { } arguments
            || result.Receipt is not { } receipt
        )
        {
            return null;
        }

        if (
            receipt.OperationId == Guid.Empty
            || receipt.InventoryItemId == Guid.Empty
            || receipt.InventoryTransactionId == Guid.Empty
            || receipt.CommittedAt == default
            || receipt.CommittedAt.Offset != TimeSpan.Zero
            || arguments.CanonicalIngredientId is not { } ingredientId
            || ingredientId == Guid.Empty
            || arguments.IngredientKind is not { } ingredientKind
            || !InventoryToolDefinitions.AllowedIngredientKinds.Contains(ingredientKind)
        )
        {
            return null;
        }

        var known = new InventoryKnownIngredient(
            ingredientId,
            ingredientKind,
            arguments.OriginalName
        );
        if (
            !InventoryReceiptIntent.Matches(originalText, known, arguments)
            || !InventoryReceiptQuantity.TryNormalize(
                arguments.Amount,
                arguments.Unit,
                out var normalizedAmount,
                out var normalizedUnit,
                out _
            )
            || receipt.ReceivedAmount != normalizedAmount
            || receipt.Unit != normalizedUnit
        )
        {
            return null;
        }

        var unit = arguments.Unit switch
        {
            "g" => "г",
            "kg" => "кг",
            "ml" => "мл",
            "l" => "л",
            _ => null,
        };
        if (unit is null)
        {
            return null;
        }

        var amount = arguments
            .Amount.ToString("0.######", CultureInfo.InvariantCulture)
            .Replace('.', ',');
        return $"Записано на склад: {arguments.OriginalName} — {amount} {unit}.";
    }
}
