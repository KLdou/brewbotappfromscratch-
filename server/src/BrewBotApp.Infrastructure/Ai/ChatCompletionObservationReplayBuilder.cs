using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Validates and projects typed tool observations into safe assistant/tool replay message pairs.</summary>
internal static class ChatCompletionObservationReplayBuilder
{
    private const int minSearchTextLength = 1;
    private const int maxSearchTextLength = 200;
    private const int maxIngredientFilters = 100;
    private const int minLimit = 1;
    private const int maxLimit = 200;

    public static PreparedObservation[] ValidateAndPrepareObservations(
        IReadOnlyList<InventoryTurnToolObservation> observations
    )
    {
        if (observations is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        if (observations.Count == 0)
        {
            return Array.Empty<PreparedObservation>();
        }

        var result = new PreparedObservation[observations.Count];
        var seenCallIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < observations.Count; i++)
        {
            var observation = observations[i];
            if (
                observation is null
                || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(observation.CallId)
                || !seenCallIds.Add(observation.CallId)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                );
            }

            result[i] = observation switch
            {
                InventoryDetailedToolObservation detailed => PrepareDetailedObservation(detailed),
                InventoryPackageHistoryToolObservation history => PreparePackageHistoryObservation(
                    history
                ),
                CanonicalIngredientSearchToolObservation canonical => PrepareCanonicalObservation(
                    canonical
                ),
                _ => throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                ),
            };
        }

        return result;
    }

    public static void WriteObservationPair(Utf8JsonWriter writer, PreparedObservation observation)
    {
        writer.WriteStartObject();
        writer.WriteString("role", "assistant");
        writer.WriteNull("content");
        writer.WriteStartArray("tool_calls");
        writer.WriteStartObject();
        writer.WriteString("id", observation.CallId);
        writer.WriteString("type", "function");
        writer.WriteStartObject("function");
        writer.WriteString("name", observation.ToolName);
        writer.WriteString("arguments", observation.ArgumentsJson);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();

        writer.WriteStartObject();
        writer.WriteString("role", "tool");
        writer.WriteString("tool_call_id", observation.CallId);
        writer.WriteString("content", observation.ResultJson);
        writer.WriteEndObject();
    }

    private static PreparedObservation PrepareDetailedObservation(
        InventoryDetailedToolObservation observation
    )
    {
        var page = observation.Page;
        if (page is null || page.Query is null || page.Items is null || page.TotalRows < 0)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        ValidatePaging(page.Query.Offset, page.Query.Limit);
        var queryIngredients = ValidateQueryIngredients(page.Query.Ingredients);

        var argumentsJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            WriteQueryIngredientsIfSpecified(writer, queryIngredients);
            writer.WriteBoolean("includeArchived", page.Query.IncludeArchived);
            writer.WriteBoolean("includeEmpty", page.Query.IncludeEmpty);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        var resultJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartArray("items");
            foreach (var item in page.Items)
            {
                if (
                    item is null
                    || item.Ingredient is null
                    || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(item.Name)
                    || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(item.Unit)
                    || item.PackageCount < 0
                )
                {
                    throw new ChatCompletionRequestException(
                        ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                    );
                }

                ValidateResultIngredientIdentity(item.Ingredient);

                writer.WriteStartObject();
                writer.WritePropertyName("ingredient");
                WriteIngredientIdentity(writer, item.Ingredient);
                // Explicitly exclude internal InventoryItemId.
                writer.WriteString("name", item.Name);
                writer.WriteString("unit", item.Unit);
                writer.WriteNumber("amount", item.Amount);
                writer.WriteNumber("packageCount", item.PackageCount);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteNumber("totalRows", page.TotalRows);
            writer.WriteBoolean("hasMore", page.HasMore);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        return new PreparedObservation(
            observation.CallId,
            InventoryToolNames.GetDetailed,
            argumentsJson,
            resultJson
        );
    }

    private static PreparedObservation PreparePackageHistoryObservation(
        InventoryPackageHistoryToolObservation observation
    )
    {
        var page = observation.Page;
        if (
            page is null
            || page.Query is null
            || page.Items is null
            || page.PackageId == Guid.Empty
            || page.Query.PackageId == Guid.Empty
            || page.PackageId != page.Query.PackageId
            || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(page.Unit)
            || page.TotalRows < 0
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        ValidatePaging(page.Query.Offset, page.Query.Limit);

        var argumentsJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("packageId", page.Query.PackageId.ToString("D"));
            writer.WriteBoolean("includeArchived", page.Query.IncludeArchived);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        var resultJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("packageId", page.PackageId.ToString("D"));
            writer.WriteString("unit", page.Unit);
            writer.WriteStartArray("items");
            foreach (var movement in page.Items)
            {
                if (
                    movement is null
                    || movement.PackageId != page.PackageId
                    || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(movement.Kind)
                    || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(movement.Unit)
                )
                {
                    throw new ChatCompletionRequestException(
                        ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                    );
                }

                // Explicitly exclude movement Id, OperationId, CorrectionOfId, and free-form Reason.
                writer.WriteStartObject();
                writer.WriteString("kind", movement.Kind);
                writer.WriteNumber("amountDelta", movement.AmountDelta);
                writer.WriteString("unit", movement.Unit);
                if (movement.OccurredAt.HasValue)
                {
                    writer.WriteString(
                        "occurredAt",
                        movement.OccurredAt.Value.ToString("O", CultureInfo.InvariantCulture)
                    );
                }

                writer.WriteString(
                    "createdAt",
                    movement.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
                );
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteNumber("totalRows", page.TotalRows);
            writer.WriteBoolean("hasMore", page.HasMore);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        return new PreparedObservation(
            observation.CallId,
            InventoryToolNames.ListPackageHistory,
            argumentsJson,
            resultJson
        );
    }

    private static PreparedObservation PrepareCanonicalObservation(
        CanonicalIngredientSearchToolObservation observation
    )
    {
        var page = observation.Page;
        if (
            page is null
            || page.Query is null
            || page.Items is null
            || page.TotalRows < 0
            || !Enum.IsDefined(page.MatchStatus)
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        if (
            page.Query.Text is null
            || ChatCompletionRequestJsonHelpers.HasUnpairedSurrogate(page.Query.Text)
            || page.Query.Text.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        var trimmedText = page.Query.Text.Trim();
        if (
            trimmedText.Length < ChatCompletionObservationReplayBuilder.minSearchTextLength
            || trimmedText.Length > ChatCompletionObservationReplayBuilder.maxSearchTextLength
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        ValidatePaging(page.Query.Offset, page.Query.Limit);
        var queryIngredients = ValidateQueryIngredients(page.Query.Ingredients);

        var argumentsJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("text", trimmedText);
            WriteQueryIngredientsIfSpecified(writer, queryIngredients);
            writer.WriteBoolean("includeInactive", page.Query.IncludeInactive);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        var resultJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("matchStatus", page.MatchStatus.ToString());
            writer.WriteStartArray("items");
            foreach (var candidate in page.Items)
            {
                if (
                    candidate is null
                    || candidate.Ingredient is null
                    || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(candidate.Name)
                    || (
                        candidate.ParentName is not null
                        && ChatCompletionRequestJsonHelpers.HasUnpairedSurrogate(
                            candidate.ParentName
                        )
                    )
                )
                {
                    throw new ChatCompletionRequestException(
                        ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                    );
                }

                ValidateResultIngredientIdentity(candidate.Ingredient);
                if (candidate.ParentIngredient is not null)
                {
                    ValidateResultIngredientIdentity(candidate.ParentIngredient);
                }

                writer.WriteStartObject();
                writer.WritePropertyName("ingredient");
                WriteIngredientIdentity(writer, candidate.Ingredient);
                writer.WriteString("name", candidate.Name);
                if (candidate.ParentIngredient is not null)
                {
                    writer.WritePropertyName("parentIngredient");
                    WriteIngredientIdentity(writer, candidate.ParentIngredient);
                }

                if (candidate.ParentName is not null)
                {
                    writer.WriteString("parentName", candidate.ParentName);
                }

                writer.WriteBoolean("isActive", candidate.IsActive);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteNumber("totalRows", page.TotalRows);
            writer.WriteBoolean("hasMore", page.HasMore);
            writer.WriteNumber("offset", page.Query.Offset);
            writer.WriteNumber("limit", page.Query.Limit);
            writer.WriteEndObject();
        });

        return new PreparedObservation(
            observation.CallId,
            InventoryToolNames.CanonicalSearchIngredients,
            argumentsJson,
            resultJson
        );
    }

    private static void ValidatePaging(int offset, int limit)
    {
        if (
            offset < 0
            || limit < ChatCompletionObservationReplayBuilder.minLimit
            || limit > ChatCompletionObservationReplayBuilder.maxLimit
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }
    }

    private static IngredientIdentity[]? ValidateQueryIngredients(
        IReadOnlyList<IngredientIdentity>? ingredients
    )
    {
        if (ingredients is null)
        {
            return null;
        }

        if (ingredients.Count > ChatCompletionObservationReplayBuilder.maxIngredientFilters)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        var result = new IngredientIdentity[ingredients.Count];
        for (var i = 0; i < ingredients.Count; i++)
        {
            var identity = ingredients[i];
            if (identity is null)
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                );
            }

            ValidateResultIngredientIdentity(identity);
            if (identity.IngredientKind is null && !identity.CanonicalIngredientId.HasValue)
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidObservations
                );
            }

            result[i] = identity;
        }

        return result;
    }

    private static void ValidateResultIngredientIdentity(IngredientIdentity identity)
    {
        if (
            identity.IngredientKind is not null
            && !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(identity.IngredientKind)
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }

        if (
            identity.CanonicalIngredientId.HasValue
            && identity.CanonicalIngredientId.Value == Guid.Empty
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidObservations
            );
        }
    }

    private static void WriteQueryIngredientsIfSpecified(
        Utf8JsonWriter writer,
        IngredientIdentity[]? ingredients
    )
    {
        if (ingredients is null)
        {
            return;
        }

        writer.WriteStartArray("ingredients");
        foreach (var identity in ingredients)
        {
            WriteIngredientIdentity(writer, identity);
        }

        writer.WriteEndArray();
    }

    private static void WriteIngredientIdentity(Utf8JsonWriter writer, IngredientIdentity identity)
    {
        writer.WriteStartObject();
        if (identity.IngredientKind is not null)
        {
            writer.WriteString("ingredientKind", identity.IngredientKind);
        }

        if (identity.CanonicalIngredientId.HasValue)
        {
            writer.WriteString(
                "canonicalIngredientId",
                identity.CanonicalIngredientId.Value.ToString("D")
            );
        }

        writer.WriteEndObject();
    }

    internal sealed record PreparedObservation(
        string CallId,
        string ToolName,
        string ArgumentsJson,
        string ResultJson
    );
}
