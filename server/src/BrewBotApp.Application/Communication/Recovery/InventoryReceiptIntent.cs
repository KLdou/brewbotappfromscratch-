using System.Globalization;
using System.Text.RegularExpressions;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Communication.Recovery;

/// <summary>
/// Checks evidence for a narrow, affirmative purchase utterance. A match is not authorization;
/// a nonmatch does not imply the user did not intend a purchase.
/// </summary>
public static partial class InventoryReceiptIntent
{
    private const int maxTextLength = 256;
    private const int maxNameLength = 128;

    private static readonly HashSet<string> purchaseVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "купил",
        "купила",
        "купили",
    };

    private static readonly Dictionary<string, string> unitCodes = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["g"] = "g",
        ["г"] = "g",
        ["kg"] = "kg",
        ["кг"] = "kg",
        ["ml"] = "ml",
        ["мл"] = "ml",
        ["l"] = "l",
        ["л"] = "l",
    };

    /// <summary>
    /// Resolves only an exact, unique active catalog match for a name parsed from the utterance.
    /// The returned evidence still needs to be matched against a proposal before any receipt.
    /// </summary>
    public static async Task<InventoryKnownIngredient?> ResolveAsync(
        string? text,
        ICanonicalIngredientQueries queries,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(queries);
        cancellationToken.ThrowIfCancellationRequested();

        if (Parse(text) is not { } purchase)
        {
            return null;
        }

        var query = new CanonicalIngredientSearchQuery(purchase.Name, Limit: 2);
        var result = await queries.SearchAsync(query, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (
            result is not { IsSuccess: true, Value: { } page }
            || page.Query != query
            || page.MatchStatus != CanonicalIngredientMatchStatus.Unique
            || page.TotalRows != 1
            || page.HasMore
            || page.Items is not { Count: 1 } items
        )
        {
            return null;
        }

        if (
            items[0] is not { IsActive: true, Ingredient: { } ingredient } candidate
            || ingredient.CanonicalIngredientId is not { } id
            || ingredient.IngredientKind is not { } kind
            || id == Guid.Empty
            || !InventoryToolDefinitions.AllowedIngredientKinds.Contains(kind)
            || (purchase.Kind is not null && purchase.Kind != kind)
            || !string.Equals(purchase.Name, candidate.Name, StringComparison.OrdinalIgnoreCase)
        )
        {
            return null;
        }

        return new InventoryKnownIngredient(id, kind, candidate.Name);
    }

    public static bool Matches(
        string? text,
        InventoryKnownIngredient? known,
        InventoryReceiptArguments? proposal
    ) =>
        known is not null
        && proposal is not null
        && known.CanonicalIngredientId != Guid.Empty
        && proposal.CanonicalIngredientId == known.CanonicalIngredientId
        && proposal.PurchasedOn is null
        && string.Equals(proposal.OriginalName, known.Name, StringComparison.OrdinalIgnoreCase)
        && (proposal.IngredientKind is null || MatchesKind(proposal.IngredientKind, known))
        && Parse(text) is { } purchase
        && string.Equals(purchase.Name, known.Name, StringComparison.OrdinalIgnoreCase)
        && (purchase.Kind is null || MatchesKind(purchase.Kind, known))
        && string.Equals(purchase.Unit, proposal.Unit, StringComparison.Ordinal)
        && purchase.Amount == proposal.Amount;

    private static Purchase? Parse(string? text)
    {
        if (text is not { Length: > 0 and <= maxTextLength })
        {
            return null;
        }

        var match = PurchasePattern().Match(text);
        if (
            !match.Success
            || !InventoryReceiptIntent.purchaseVerbs.Contains(match.Groups["verb"].Value)
            || !InventoryReceiptIntent.unitCodes.TryGetValue(
                match.Groups["unit"].Value,
                out var unit
            )
        )
        {
            return null;
        }

        var name = match.Groups["name"].Value;
        if (
            name.Length > maxNameLength
            || name.Split(' ').Any(IsCoordination)
            || !decimal.TryParse(
                match.Groups["amount"].Value.Replace(',', '.'),
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var amount
            )
            || !InventoryReceiptQuantity.TryNormalize(amount, unit, out _, out _, out _)
        )
        {
            return null;
        }

        var kindNoun = match.Groups["kind"];
        string? kind = null;
        if (kindNoun.Success)
        {
            kind = kindNoun.Value.Equals("солода", StringComparison.OrdinalIgnoreCase)
                ? "Malt"
                : "Hop";
        }

        return new Purchase(name, amount, unit, kind);
    }

    // Standalone conjunctions can introduce another ingredient or command instead of a name.
    private static bool IsCoordination(string token) =>
        token.Equals("и", StringComparison.OrdinalIgnoreCase)
        || token.Equals("или", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesKind(string kind, InventoryKnownIngredient known) =>
        !string.IsNullOrWhiteSpace(kind)
        && string.Equals(kind, known.IngredientKind, StringComparison.OrdinalIgnoreCase);

    // Anchor the whole utterance, use only ordinary spaces, and separate name tokens with one space.
    [GeneratedRegex(
        @"\A *(?<verb>[А-Яа-я]+) +(?<amount>(?:0|[1-9][0-9]*)(?:[.,][0-9]{1,6})?) *"
            + @"(?<unit>[A-Za-zА-Яа-я]+) +(?:(?<kind>(?i:солода|хмеля)) +)?"
            + @"(?<name>[\p{L}\p{Nd}]+(?:[ -][\p{L}\p{Nd}]+)*)\.? *\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex PurchasePattern();

    private sealed record Purchase(string Name, decimal Amount, string Unit, string? Kind);
}
