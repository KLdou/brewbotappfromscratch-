using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Turns;

public enum InventoryTokenUsageKind
{
    Actual = 1,
    Estimated = 2,
}

public sealed record InventoryTokenUsage(
    int InputTokens,
    int OutputTokens,
    InventoryTokenUsageKind Kind
);

public sealed record InventoryToolCallProposal(
    string? CallId,
    string? ToolName,
    string? ArgumentsJson
);

public abstract record InventoryTurnToolObservation(string CallId, string ToolName);

public sealed record InventoryDetailedToolObservation(string CallId, InventoryDetailedPage Page)
    : InventoryTurnToolObservation(CallId, InventoryToolNames.GetDetailed);

public sealed record InventoryPackageHistoryToolObservation(
    string CallId,
    InventoryPackageHistoryPage Page
) : InventoryTurnToolObservation(CallId, InventoryToolNames.ListPackageHistory);

public sealed record CanonicalIngredientSearchToolObservation(
    string CallId,
    CanonicalIngredientSearchPage Page
) : InventoryTurnToolObservation(CallId, InventoryToolNames.CanonicalSearchIngredients);

public sealed record InventoryTurnModelRequest(
    Guid CorrelationId,
    string UserText,
    IReadOnlyList<ToolDefinition> AvailableTools,
    int RemainingTokenBudget,
    IReadOnlyList<InventoryTurnToolObservation> ToolObservations,
    InventoryTurnModelContext? Context = null
);

public sealed record InventoryTurnModelStepResult(
    InventoryToolCallProposal? Proposal,
    string? FinalText,
    InventoryTokenUsage Usage
);

public interface IInventoryTextTurnModel
{
    Task<InventoryTurnModelStepResult> StepAsync(
        InventoryTurnModelRequest request,
        CancellationToken cancellationToken = default
    );
}
