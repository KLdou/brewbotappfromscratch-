using System.Globalization;
using System.Text.RegularExpressions;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Communication.Recovery;

/// <summary>
/// Checks whether a narrow, affirmative purchase utterance supplies evidence for this exact receipt.
/// A match is not authorization; a nonmatch does not imply the user did not intend a purchase.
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

    public static bool Matches(
        string? text,
        InventoryKnownIngredient? known,
        InventoryReceiptArguments? proposal
    )
    {
        if (
            text is not { Length: > 0 and <= maxTextLength }
            || known is null
            || known.Name is not { Length: > 0 and <= maxNameLength }
            || proposal is null
            || known.CanonicalIngredientId == Guid.Empty
            || proposal.CanonicalIngredientId != known.CanonicalIngredientId
            || proposal.PurchasedOn is not null
            || !string.Equals(proposal.OriginalName, known.Name, StringComparison.OrdinalIgnoreCase)
            || (proposal.IngredientKind is not null && !MatchesKind(proposal.IngredientKind, known))
        )
        {
            return false;
        }

        var match = PurchasePattern().Match(text);
        if (
            !match.Success
            || !InventoryReceiptIntent.purchaseVerbs.Contains(match.Groups["verb"].Value)
            || !InventoryReceiptIntent.unitCodes.TryGetValue(
                match.Groups["unit"].Value,
                out var unit
            )
            || !string.Equals(unit, proposal.Unit, StringComparison.Ordinal)
            || !string.Equals(
                match.Groups["name"].Value,
                known.Name,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        var kindNoun = match.Groups["kind"];
        if (kindNoun.Success)
        {
            var kind = kindNoun.Value.Equals("солода", StringComparison.OrdinalIgnoreCase)
                ? "Malt"
                : "Hop";
            if (!MatchesKind(kind, known))
            {
                return false;
            }
        }

        return decimal.TryParse(
                match.Groups["amount"].Value.Replace(',', '.'),
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var amount
            )
            && amount == proposal.Amount
            && InventoryReceiptQuantity.TryNormalize(amount, unit, out _, out _, out _);
    }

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
}
