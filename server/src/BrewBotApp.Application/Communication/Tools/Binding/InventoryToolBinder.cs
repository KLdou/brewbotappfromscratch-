using System.Globalization;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Communication.Tools.Binding;

public sealed class InventoryToolBinder : IInventoryToolBinder
{
    private const int maxIngredientFilters = InventoryToolDefinitions.MaxIngredientFilters;
    private const int minSearchTextLength = InventoryToolDefinitions.MinSearchTextLength;
    private const int maxSearchTextLength = InventoryToolDefinitions.MaxSearchTextLength;
    private const int defaultOffset = InventoryToolDefinitions.DefaultOffset;
    private const int defaultLimit = InventoryToolDefinitions.DefaultLimit;
    private const int minLimit = InventoryToolDefinitions.MinLimit;
    private const int maxLimit = InventoryToolDefinitions.MaxLimit;

    private static readonly UTF8Encoding strictUtf8Encoding = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

    private static readonly HashSet<string> allowedIngredientKinds =
        InventoryToolDefinitions.AllowedIngredientKinds;

    public IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return InventoryToolDefinitions.GetDefinitions(policy);
    }

    public InventoryToolBindingResult Bind(
        InventoryToolPolicy policy,
        string? toolName,
        string? argumentsJson
    )
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (!IsToolAllowed(policy, toolName))
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.ToolNotAvailable,
                null,
                "The requested tool is not available under the current policy."
            );
        }

        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidJson,
                null,
                "Tool arguments must be a valid JSON object."
            );
        }

        byte[] utf8Bytes;
        try
        {
            utf8Bytes = strictUtf8Encoding.GetBytes(argumentsJson);
        }
        catch (EncoderFallbackException)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidJson,
                null,
                "Tool arguments contain invalid UTF-8 characters."
            );
        }

        try
        {
            var reader = new Utf8JsonReader(
                utf8Bytes,
                new JsonReaderOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                }
            );

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Tool arguments must be a valid JSON object."
                );
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidRootType,
                    null,
                    "Tool arguments root must be a JSON object."
                );
            }

            var result = toolName switch
            {
                InventoryToolNames.GetDetailed => ParseGetDetailed(ref reader),
                InventoryToolNames.ListPackageHistory => ParseListPackageHistory(ref reader),
                InventoryToolNames.RecordReceipt => ParseRecordReceipt(ref reader),
                InventoryToolNames.CanonicalSearchIngredients => ParseCanonicalSearchIngredients(
                    ref reader
                ),
                _ => InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.ToolNotAvailable,
                    null,
                    "The requested tool is not available under the current policy."
                ),
            };

            if (!result.IsSuccess)
            {
                return result;
            }

            if (reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Tool arguments must not contain trailing JSON tokens."
                );
            }

            return result;
        }
        catch (JsonException)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidJson,
                null,
                "Tool arguments contain malformed JSON."
            );
        }
        catch (InvalidOperationException)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidJson,
                null,
                "Tool arguments contain an invalid Unicode escape sequence."
            );
        }
    }

    private static bool IsToolAllowed(InventoryToolPolicy policy, string? toolName)
    {
        if (string.IsNullOrEmpty(toolName))
        {
            return false;
        }

        if (policy.RestrictToDetailedRead)
        {
            return policy.InventoryGroupEnabled
                && string.Equals(
                    toolName,
                    InventoryToolNames.GetDetailed,
                    StringComparison.Ordinal
                );
        }

        if (
            string.Equals(
                toolName,
                InventoryToolNames.CanonicalSearchIngredients,
                StringComparison.Ordinal
            )
        )
        {
            return policy.CanonicalGroupEnabled;
        }

        if (!policy.InventoryGroupEnabled)
        {
            return false;
        }

        if (
            string.Equals(toolName, InventoryToolNames.GetDetailed, StringComparison.Ordinal)
            || string.Equals(
                toolName,
                InventoryToolNames.ListPackageHistory,
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }

        return policy.MutationsPermitted
            && string.Equals(toolName, InventoryToolNames.RecordReceipt, StringComparison.Ordinal);
    }

    private static InventoryToolBindingResult ParseGetDetailed(ref Utf8JsonReader reader)
    {
        IReadOnlyList<IngredientIdentity>? ingredients = null;
        var includeArchived = false;
        var includeEmpty = false;
        var offset = defaultOffset;
        var limit = defaultLimit;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return InventoryToolBindingResult.Success(
                    new BoundInventoryGetDetailedCall(
                        new InventoryDetailedQuery(
                            ingredients,
                            includeArchived,
                            includeEmpty,
                            offset,
                            limit
                        )
                    )
                );
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Expected a JSON property name."
                );
            }

            var propertyName = reader.GetString()!;
            if (!seenProperties.Add(propertyName))
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.DuplicateProperty,
                    null,
                    "Duplicate property in tool arguments."
                );
            }

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Unexpected end of JSON arguments."
                );
            }

            switch (propertyName)
            {
                case "ingredients":
                    var ingredientsFailure = TryParseIngredients(ref reader, out ingredients);
                    if (ingredientsFailure is not null)
                    {
                        return ingredientsFailure;
                    }

                    break;
                case "includeArchived":
                    var archivedFailure = TryReadBoolean(
                        ref reader,
                        "includeArchived",
                        out includeArchived
                    );
                    if (archivedFailure is not null)
                    {
                        return archivedFailure;
                    }

                    break;
                case "includeEmpty":
                    var emptyFailure = TryReadBoolean(ref reader, "includeEmpty", out includeEmpty);
                    if (emptyFailure is not null)
                    {
                        return emptyFailure;
                    }

                    break;
                case "offset":
                    var offsetFailure = TryReadOffset(ref reader, out offset);
                    if (offsetFailure is not null)
                    {
                        return offsetFailure;
                    }

                    break;
                case "limit":
                    var limitFailure = TryReadLimit(ref reader, out limit);
                    if (limitFailure is not null)
                    {
                        return limitFailure;
                    }

                    break;
                default:
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.UnknownProperty,
                        null,
                        "Unknown property in tool arguments."
                    );
            }
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            null,
            "Unexpected end of JSON object."
        );
    }

    private static InventoryToolBindingResult? TryParseIngredients(
        ref Utf8JsonReader reader,
        out IReadOnlyList<IngredientIdentity>? ingredients
    )
    {
        ingredients = null;
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                "ingredients",
                "Expected an array or null for ingredients."
            );
        }

        var items = new List<IngredientIdentity>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                ingredients =
                    items.Count == 0 ? Array.Empty<IngredientIdentity>() : items.AsReadOnly();
                return null;
            }

            if (items.Count >= maxIngredientFilters)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidPropertyValue,
                    "ingredients",
                    "Too many ingredient filters."
                );
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidPropertyType,
                    "ingredients",
                    "Each ingredient filter must be a JSON object."
                );
            }

            var itemFailure = TryParseIngredientIdentity(ref reader, out var identity);
            if (itemFailure is not null)
            {
                return itemFailure;
            }

            items.Add(identity!);
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            "ingredients",
            "Unexpected end of ingredients array."
        );
    }

    private static InventoryToolBindingResult? TryParseIngredientIdentity(
        ref Utf8JsonReader reader,
        out IngredientIdentity? identity
    )
    {
        identity = null;
        string? ingredientKind = null;
        Guid? canonicalIngredientId = null;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (ingredientKind is null && canonicalIngredientId is null)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.InvalidPropertyValue,
                        "ingredients",
                        "Ingredient filter must specify ingredientKind or canonicalIngredientId."
                    );
                }

                identity = new IngredientIdentity(ingredientKind, canonicalIngredientId);
                return null;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    "ingredients",
                    "Expected a JSON property name."
                );
            }

            var propertyName = reader.GetString()!;
            if (!seenProperties.Add(propertyName))
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.DuplicateProperty,
                    "ingredients",
                    "Duplicate property in ingredient filter."
                );
            }

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    "ingredients",
                    "Unexpected end of JSON object."
                );
            }

            switch (propertyName)
            {
                case "ingredientKind":
                    if (reader.TokenType == JsonTokenType.Null)
                    {
                        ingredientKind = null;
                    }
                    else if (reader.TokenType == JsonTokenType.String)
                    {
                        var kindValue = reader.GetString()!;
                        if (!allowedIngredientKinds.Contains(kindValue))
                        {
                            return InventoryToolBindingResult.Failure(
                                InventoryToolBindingErrorCode.InvalidPropertyValue,
                                "ingredientKind",
                                "Unsupported ingredientKind value."
                            );
                        }

                        ingredientKind = kindValue;
                    }
                    else
                    {
                        return InventoryToolBindingResult.Failure(
                            InventoryToolBindingErrorCode.InvalidPropertyType,
                            "ingredientKind",
                            "Expected a string or null for ingredientKind."
                        );
                    }

                    break;
                case "canonicalIngredientId":
                    var guidFailure = TryReadNullableGuid(
                        ref reader,
                        "canonicalIngredientId",
                        out canonicalIngredientId
                    );
                    if (guidFailure is not null)
                    {
                        return guidFailure;
                    }

                    break;
                default:
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.UnknownProperty,
                        "ingredients",
                        "Unknown property in ingredient filter."
                    );
            }
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            "ingredients",
            "Unexpected end of ingredient filter object."
        );
    }

    private static InventoryToolBindingResult ParseListPackageHistory(ref Utf8JsonReader reader)
    {
        Guid? packageId = null;
        var hasPackageId = false;
        var includeArchived = false;
        var offset = defaultOffset;
        var limit = defaultLimit;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!hasPackageId || !packageId.HasValue)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.MissingRequiredProperty,
                        "packageId",
                        "Missing required property packageId."
                    );
                }

                return InventoryToolBindingResult.Success(
                    new BoundInventoryListPackageHistoryCall(
                        new InventoryPackageHistoryQuery(
                            packageId.Value,
                            includeArchived,
                            offset,
                            limit
                        )
                    )
                );
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Expected a JSON property name."
                );
            }

            var propertyName = reader.GetString()!;
            if (!seenProperties.Add(propertyName))
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.DuplicateProperty,
                    null,
                    "Duplicate property in tool arguments."
                );
            }

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Unexpected end of JSON arguments."
                );
            }

            switch (propertyName)
            {
                case "packageId":
                    hasPackageId = true;
                    var packageIdFailure = TryReadRequiredGuid(
                        ref reader,
                        "packageId",
                        out var parsedPackageId
                    );
                    if (packageIdFailure is not null)
                    {
                        return packageIdFailure;
                    }

                    packageId = parsedPackageId;
                    break;
                case "includeArchived":
                    var archivedFailure = TryReadBoolean(
                        ref reader,
                        "includeArchived",
                        out includeArchived
                    );
                    if (archivedFailure is not null)
                    {
                        return archivedFailure;
                    }

                    break;
                case "offset":
                    var offsetFailure = TryReadOffset(ref reader, out offset);
                    if (offsetFailure is not null)
                    {
                        return offsetFailure;
                    }

                    break;
                case "limit":
                    var limitFailure = TryReadLimit(ref reader, out limit);
                    if (limitFailure is not null)
                    {
                        return limitFailure;
                    }

                    break;
                default:
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.UnknownProperty,
                        null,
                        "Unknown property in tool arguments."
                    );
            }
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            null,
            "Unexpected end of JSON object."
        );
    }

    private static InventoryToolBindingResult ParseRecordReceipt(ref Utf8JsonReader reader)
    {
        string? originalName = null;
        var hasOriginalName = false;
        decimal amount = 0m;
        var hasAmount = false;
        string? unit = null;
        var hasUnit = false;
        Guid? canonicalIngredientId = null;
        string? ingredientKind = null;
        DateOnly? purchasedOn = null;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!hasOriginalName || originalName is null)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.MissingRequiredProperty,
                        "originalName",
                        "Missing required property originalName."
                    );
                }

                if (!hasAmount)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.MissingRequiredProperty,
                        "amount",
                        "Missing required property amount."
                    );
                }

                if (!hasUnit || unit is null)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.MissingRequiredProperty,
                        "unit",
                        "Missing required property unit."
                    );
                }

                return InventoryToolBindingResult.Success(
                    new BoundInventoryRecordReceiptCall(
                        new InventoryReceiptArguments(
                            OriginalName: originalName,
                            Amount: amount,
                            Unit: unit,
                            CanonicalIngredientId: canonicalIngredientId,
                            IngredientKind: ingredientKind,
                            PurchasedOn: purchasedOn
                        )
                    )
                );
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Expected a JSON property name."
                );
            }

            var propertyName = reader.GetString()!;
            if (!seenProperties.Add(propertyName))
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.DuplicateProperty,
                    null,
                    "Duplicate property in tool arguments."
                );
            }

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Unexpected end of JSON arguments."
                );
            }

            switch (propertyName)
            {
                case "originalName":
                    hasOriginalName = true;
                    var nameFailure = TryReadRequiredNonBlankString(
                        ref reader,
                        "originalName",
                        out originalName
                    );
                    if (nameFailure is not null)
                    {
                        return nameFailure;
                    }

                    break;
                case "amount":
                    hasAmount = true;
                    var amountFailure = TryReadExactPositiveDecimal(
                        ref reader,
                        "amount",
                        out amount
                    );
                    if (amountFailure is not null)
                    {
                        return amountFailure;
                    }

                    break;
                case "unit":
                    hasUnit = true;
                    var unitFailure = TryReadRequiredNonBlankString(ref reader, "unit", out unit);
                    if (unitFailure is not null)
                    {
                        return unitFailure;
                    }

                    break;
                case "canonicalIngredientId":
                    var guidFailure = TryReadNullableGuid(
                        ref reader,
                        "canonicalIngredientId",
                        out canonicalIngredientId
                    );
                    if (guidFailure is not null)
                    {
                        return guidFailure;
                    }

                    break;
                case "ingredientKind":
                    if (reader.TokenType == JsonTokenType.Null)
                    {
                        ingredientKind = null;
                    }
                    else if (reader.TokenType == JsonTokenType.String)
                    {
                        ingredientKind = reader.GetString()!;
                    }
                    else
                    {
                        return InventoryToolBindingResult.Failure(
                            InventoryToolBindingErrorCode.InvalidPropertyType,
                            "ingredientKind",
                            "Expected a string or null for ingredientKind."
                        );
                    }

                    break;
                case "purchasedOn":
                    var dateFailure = TryReadNullableDateOnly(
                        ref reader,
                        "purchasedOn",
                        out purchasedOn
                    );
                    if (dateFailure is not null)
                    {
                        return dateFailure;
                    }

                    break;
                default:
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.UnknownProperty,
                        null,
                        "Unknown property in tool arguments."
                    );
            }
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            null,
            "Unexpected end of JSON object."
        );
    }

    private static InventoryToolBindingResult ParseCanonicalSearchIngredients(
        ref Utf8JsonReader reader
    )
    {
        string? text = null;
        var hasText = false;
        IReadOnlyList<IngredientIdentity>? ingredients = null;
        var includeInactive = false;
        var offset = defaultOffset;
        var limit = defaultLimit;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!hasText || text is null)
                {
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.MissingRequiredProperty,
                        "text",
                        "Missing required property text."
                    );
                }

                return InventoryToolBindingResult.Success(
                    new BoundCanonicalSearchIngredientsCall(
                        new CanonicalIngredientSearchQuery(
                            text,
                            ingredients,
                            includeInactive,
                            offset,
                            limit
                        )
                    )
                );
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Expected a JSON property name."
                );
            }

            var propertyName = reader.GetString()!;
            if (!seenProperties.Add(propertyName))
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.DuplicateProperty,
                    null,
                    "Duplicate property in tool arguments."
                );
            }

            if (!reader.Read())
            {
                return InventoryToolBindingResult.Failure(
                    InventoryToolBindingErrorCode.InvalidJson,
                    null,
                    "Unexpected end of JSON arguments."
                );
            }

            switch (propertyName)
            {
                case "text":
                    hasText = true;
                    var textFailure = TryReadCanonicalSearchText(ref reader, out text);
                    if (textFailure is not null)
                    {
                        return textFailure;
                    }

                    break;
                case "ingredients":
                    var ingredientsFailure = TryParseIngredients(ref reader, out ingredients);
                    if (ingredientsFailure is not null)
                    {
                        return ingredientsFailure;
                    }

                    break;
                case "includeInactive":
                    var inactiveFailure = TryReadBoolean(
                        ref reader,
                        "includeInactive",
                        out includeInactive
                    );
                    if (inactiveFailure is not null)
                    {
                        return inactiveFailure;
                    }

                    break;
                case "offset":
                    var offsetFailure = TryReadOffset(ref reader, out offset);
                    if (offsetFailure is not null)
                    {
                        return offsetFailure;
                    }

                    break;
                case "limit":
                    var limitFailure = TryReadLimit(ref reader, out limit);
                    if (limitFailure is not null)
                    {
                        return limitFailure;
                    }

                    break;
                default:
                    return InventoryToolBindingResult.Failure(
                        InventoryToolBindingErrorCode.UnknownProperty,
                        null,
                        "Unknown property in tool arguments."
                    );
            }
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidJson,
            null,
            "Unexpected end of JSON object."
        );
    }

    private static InventoryToolBindingResult? TryReadCanonicalSearchText(
        ref Utf8JsonReader reader,
        out string? value
    )
    {
        value = null;
        if (reader.TokenType != JsonTokenType.String)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                "text",
                "Expected a string value for text."
            );
        }

        var raw = reader.GetString()!;
        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                "text",
                "Search text must not contain NUL characters."
            );
        }

        var trimmed = raw.Trim();
        if (trimmed.Length < minSearchTextLength || trimmed.Length > maxSearchTextLength)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                "text",
                "Search text length must be between 1 and 200 UTF-16 code units after trimming."
            );
        }

        value = trimmed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadBoolean(
        ref Utf8JsonReader reader,
        string field,
        out bool value
    )
    {
        value = false;
        if (reader.TokenType == JsonTokenType.True)
        {
            value = true;
            return null;
        }

        if (reader.TokenType == JsonTokenType.False)
        {
            value = false;
            return null;
        }

        return InventoryToolBindingResult.Failure(
            InventoryToolBindingErrorCode.InvalidPropertyType,
            field,
            "Expected a boolean value."
        );
    }

    private static InventoryToolBindingResult? TryReadOffset(
        ref Utf8JsonReader reader,
        out int offset
    )
    {
        offset = defaultOffset;
        if (reader.TokenType != JsonTokenType.Number)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                "offset",
                "Expected an integer for offset."
            );
        }

        if (!reader.TryGetInt32(out var parsed) || parsed < 0)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                "offset",
                "Offset must be an integer between 0 and Int32.MaxValue."
            );
        }

        offset = parsed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadLimit(
        ref Utf8JsonReader reader,
        out int limit
    )
    {
        limit = defaultLimit;
        if (reader.TokenType != JsonTokenType.Number)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                "limit",
                "Expected an integer for limit."
            );
        }

        if (!reader.TryGetInt32(out var parsed) || parsed < minLimit || parsed > maxLimit)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                "limit",
                "Limit must be an integer between 1 and 200."
            );
        }

        limit = parsed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadRequiredGuid(
        ref Utf8JsonReader reader,
        string field,
        out Guid value
    )
    {
        value = Guid.Empty;
        if (reader.TokenType != JsonTokenType.String)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                field,
                "Expected a UUID string."
            );
        }

        var raw = reader.GetString();
        if (
            string.IsNullOrWhiteSpace(raw)
            || !Guid.TryParse(raw, out var parsed)
            || parsed == Guid.Empty
        )
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                field,
                "Expected a non-empty valid UUID."
            );
        }

        value = parsed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadNullableGuid(
        ref Utf8JsonReader reader,
        string field,
        out Guid? value
    )
    {
        value = null;
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        var requiredFailure = TryReadRequiredGuid(ref reader, field, out var parsed);
        if (requiredFailure is not null)
        {
            return requiredFailure;
        }

        value = parsed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadRequiredNonBlankString(
        ref Utf8JsonReader reader,
        string field,
        out string? value
    )
    {
        value = null;
        if (reader.TokenType != JsonTokenType.String)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                field,
                "Expected a string value."
            );
        }

        var raw = reader.GetString()!;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                field,
                "Expected a non-blank string value."
            );
        }

        value = raw;
        return null;
    }

    private static InventoryToolBindingResult? TryReadNullableDateOnly(
        ref Utf8JsonReader reader,
        string field,
        out DateOnly? value
    )
    {
        value = null;
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                field,
                "Expected an ISO calendar date string (yyyy-MM-dd) or null."
            );
        }

        var raw = reader.GetString();
        if (
            string.IsNullOrWhiteSpace(raw)
            || !DateOnly.TryParseExact(
                raw,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed
            )
        )
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                field,
                "Expected a valid calendar date in yyyy-MM-dd format."
            );
        }

        value = parsed;
        return null;
    }

    private static InventoryToolBindingResult? TryReadExactPositiveDecimal(
        ref Utf8JsonReader reader,
        string field,
        out decimal value
    )
    {
        value = 0m;
        if (reader.TokenType != JsonTokenType.Number)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyType,
                field,
                "Expected a JSON number."
            );
        }

        if (!reader.TryGetDecimal(out var parsed) || parsed <= 0m)
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                field,
                "Expected a positive decimal number."
            );
        }

        if (!ExactJsonDecimalParser.IsExactPositiveDecimal(reader.ValueSpan, parsed))
        {
            return InventoryToolBindingResult.Failure(
                InventoryToolBindingErrorCode.InvalidPropertyValue,
                field,
                "Decimal value cannot be represented without rounding."
            );
        }

        value = parsed;
        return null;
    }
}
