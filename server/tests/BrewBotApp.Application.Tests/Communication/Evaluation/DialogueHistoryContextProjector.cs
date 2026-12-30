using System.Text.Json;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Tests.Communication.Evaluation;

internal sealed record HistoricalPackageCandidate(Guid Id, decimal CurrentAmount, string Unit);

internal static class DialogueHistoryContextProjector
{
    private const string listPackagesToolName = "inventory_list_packages";

    public static InventoryTrustedTurnContext? Project(
        IReadOnlyList<DialogueHistoryMessage> history,
        Guid ownerUserId,
        InventoryTurnConversationScope conversationScope
    )
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(conversationScope);

        if (history.Count == 0)
        {
            return null;
        }

        var pendingToolCalls = new Dictionary<string, DialogueHistoryToolCall>(
            StringComparer.Ordinal
        );
        var seenToolCallIds = new HashSet<string>(StringComparer.Ordinal);

        InventoryKnownIngredient? knownIngredient = null;
        List<HistoricalPackageCandidate>? packageCandidates = null;
        Guid? selectedPackageId = null;
        var userAskedReceiptWithoutQuantity = false;
        var pendingReceiptClarification = false;

        for (var i = 0; i < history.Count; i++)
        {
            var entry = history[i];
            if (entry is null || string.IsNullOrWhiteSpace(entry.Role))
            {
                throw new InvalidDataException($"History entry at index {i} is missing role.");
            }

            if (string.Equals(entry.Role, "user", StringComparison.Ordinal))
            {
                var content = entry.Content ?? string.Empty;
                var lower = content.ToLowerInvariant();

                if (
                    packageCandidates is not null
                    && packageCandidates.Count > 0
                    && lower.Contains("выбира", StringComparison.Ordinal)
                    && QuantityEquivalence.TryExtractFirstQuantity(
                        content,
                        out var chosenAmount,
                        out var chosenUnit
                    )
                )
                {
                    var matchingPackages = packageCandidates
                        .Where(p =>
                            QuantityEquivalence.AreEquivalent(
                                p.CurrentAmount,
                                p.Unit,
                                chosenAmount,
                                chosenUnit
                            )
                        )
                        .ToArray();
                    if (matchingPackages.Length == 1)
                    {
                        selectedPackageId = matchingPackages[0].Id;
                    }
                }

                userAskedReceiptWithoutQuantity =
                    lower.Contains("купил", StringComparison.Ordinal)
                    && !QuantityEquivalence.TryExtractFirstQuantity(content, out _, out _);
                pendingReceiptClarification = false;
            }
            else if (string.Equals(entry.Role, "assistant", StringComparison.Ordinal))
            {
                if (entry.ToolCalls is not null)
                {
                    foreach (var toolCall in entry.ToolCalls)
                    {
                        if (
                            toolCall is null
                            || string.IsNullOrWhiteSpace(toolCall.Id)
                            || string.IsNullOrWhiteSpace(toolCall.Name)
                        )
                        {
                            throw new InvalidDataException(
                                $"History assistant tool call at index {i} has missing id or name."
                            );
                        }

                        if (!seenToolCallIds.Add(toolCall.Id))
                        {
                            throw new InvalidDataException(
                                $"Duplicate historical tool_call_id '{toolCall.Id}' detected."
                            );
                        }

                        pendingToolCalls[toolCall.Id] = toolCall;
                    }
                }
                else if (
                    userAskedReceiptWithoutQuantity && !string.IsNullOrWhiteSpace(entry.Content)
                )
                {
                    var assistantLower = entry.Content.ToLowerInvariant();
                    if (
                        (
                            assistantLower.Contains("сколько", StringComparison.Ordinal)
                            || assistantLower.Contains("количеств", StringComparison.Ordinal)
                        ) && assistantLower.Contains("единиц", StringComparison.Ordinal)
                    )
                    {
                        pendingReceiptClarification = true;
                    }
                }
            }
            else if (string.Equals(entry.Role, "tool", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(entry.ToolCallId))
                {
                    throw new InvalidDataException(
                        $"History tool message at index {i} is missing tool_call_id."
                    );
                }

                if (!pendingToolCalls.Remove(entry.ToolCallId, out var matchedCall))
                {
                    throw new InvalidDataException(
                        $"History tool message at index {i} references unmatched or already-consumed tool_call_id '{entry.ToolCallId}'."
                    );
                }

                if (string.IsNullOrWhiteSpace(entry.Content))
                {
                    throw new InvalidDataException(
                        $"History tool message for call '{entry.ToolCallId}' has empty content."
                    );
                }

                if (
                    string.Equals(
                        matchedCall.Name,
                        InventoryToolNames.CanonicalSearchIngredients,
                        StringComparison.Ordinal
                    )
                )
                {
                    knownIngredient = ParseUniqueCanonicalIngredient(entry.Content);
                }
                else if (
                    string.Equals(matchedCall.Name, listPackagesToolName, StringComparison.Ordinal)
                )
                {
                    packageCandidates = ParsePackageCandidates(entry.Content);
                    selectedPackageId = null;
                }
            }
        }

        if (pendingToolCalls.Count > 0)
        {
            throw new InvalidDataException(
                $"History contains unmatched assistant tool_call_id(s): {string.Join(", ", pendingToolCalls.Keys)}."
            );
        }

        if (
            selectedPackageId.HasValue
            && packageCandidates is not null
            && packageCandidates.Count > 0
        )
        {
            return new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: conversationScope,
                Selection: new SelectedPackageTurnSelection(
                    SelectedPackageId: selectedPackageId.Value,
                    KnownPackageIds: packageCandidates.Select(p => p.Id).ToArray()
                )
            );
        }

        if (pendingReceiptClarification && knownIngredient is not null)
        {
            return new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: conversationScope,
                Selection: new PendingReceiptClarificationTurnSelection(knownIngredient)
            );
        }

        if (knownIngredient is not null)
        {
            return new InventoryTrustedTurnContext(
                OwnerUserId: ownerUserId,
                ConversationScope: conversationScope,
                Selection: new KnownIngredientTurnSelection(knownIngredient)
            );
        }

        return null;
    }

    private static InventoryKnownIngredient? ParseUniqueCanonicalIngredient(string toolContentJson)
    {
        using var document = JsonDocument.Parse(toolContentJson);
        var root = document.RootElement;
        if (
            !root.TryGetProperty("matchStatus", out var statusElement)
            || !string.Equals(statusElement.GetString(), "Unique", StringComparison.Ordinal)
        )
        {
            return null;
        }

        if (
            !root.TryGetProperty("items", out var itemsElement)
            || itemsElement.ValueKind != JsonValueKind.Array
            || itemsElement.GetArrayLength() != 1
        )
        {
            return null;
        }

        var item = itemsElement[0];
        if (
            !item.TryGetProperty("ingredient", out var ingredientElement)
            || !ingredientElement.TryGetProperty("canonicalIngredientId", out var idElement)
            || !Guid.TryParse(idElement.GetString(), out var canonicalId)
        )
        {
            return null;
        }

        var ingredientKind = ingredientElement.TryGetProperty("ingredientKind", out var kindElement)
            ? kindElement.GetString()
            : null;
        var name = item.TryGetProperty("name", out var nameElement)
            ? nameElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new InventoryKnownIngredient(canonicalId, ingredientKind, name);
    }

    private static List<HistoricalPackageCandidate> ParsePackageCandidates(string toolContentJson)
    {
        var result = new List<HistoricalPackageCandidate>();
        using var document = JsonDocument.Parse(toolContentJson);
        var root = document.RootElement;
        if (
            !root.TryGetProperty("items", out var itemsElement)
            || itemsElement.ValueKind != JsonValueKind.Array
        )
        {
            return result;
        }

        foreach (var item in itemsElement.EnumerateArray())
        {
            if (
                !item.TryGetProperty("id", out var idElement)
                || !Guid.TryParse(idElement.GetString(), out var packageId)
                || !item.TryGetProperty("currentAmount", out var amountElement)
                || !amountElement.TryGetDecimal(out var amount)
                || !item.TryGetProperty("unit", out var unitElement)
                || unitElement.ValueKind != JsonValueKind.String
            )
            {
                continue;
            }

            var unit = unitElement.GetString();
            if (!string.IsNullOrWhiteSpace(unit))
            {
                result.Add(new HistoricalPackageCandidate(packageId, amount, unit));
            }
        }

        return result;
    }
}
