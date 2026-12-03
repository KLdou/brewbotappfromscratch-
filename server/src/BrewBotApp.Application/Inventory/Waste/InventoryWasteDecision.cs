using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Waste;

public static class InventoryWasteDecision
{
    public static bool TryCheckPhysicalStock(
        decimal currentAmount,
        decimal requestedAmount,
        out decimal remainingAmount,
        out decimal missingPhysicalAmount
    )
    {
        if (requestedAmount > currentAmount)
        {
            remainingAmount = 0m;
            missingPhysicalAmount = requestedAmount - currentAmount;
            return false;
        }

        remainingAmount = currentAmount - requestedAmount;
        missingPhysicalAmount = 0m;
        return true;
    }

    public static RecordInventoryWasteStatus DecidePostPhysicalStatus(
        InventoryWasteIntent intent,
        IReadOnlyList<InventoryBalanceShortfall> shortfalls
    )
    {
        ArgumentNullException.ThrowIfNull(shortfalls);
        return intent switch
        {
            InventoryWasteIntent.Requested => shortfalls.Count > 0
                ? RecordInventoryWasteStatus.ConfirmationRequired
                : RecordInventoryWasteStatus.Committed,
            InventoryWasteIntent.AlreadyDiscarded => RecordInventoryWasteStatus.Committed,
            _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null),
        };
    }
}
