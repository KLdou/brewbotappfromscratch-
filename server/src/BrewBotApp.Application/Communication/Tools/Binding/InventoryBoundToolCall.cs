using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Communication.Tools.Binding;

public abstract record InventoryBoundToolCall(string ToolName);

public sealed record BoundInventoryGetDetailedCall(InventoryDetailedQuery Query)
    : InventoryBoundToolCall(InventoryToolNames.GetDetailed);

public sealed record BoundInventoryListPackageHistoryCall(InventoryPackageHistoryQuery Query)
    : InventoryBoundToolCall(InventoryToolNames.ListPackageHistory);

public sealed record BoundInventoryRecordReceiptCall(InventoryReceiptArguments Arguments)
    : InventoryBoundToolCall(InventoryToolNames.RecordReceipt);

public sealed record BoundCanonicalSearchIngredientsCall(CanonicalIngredientSearchQuery Query)
    : InventoryBoundToolCall(InventoryToolNames.CanonicalSearchIngredients);
