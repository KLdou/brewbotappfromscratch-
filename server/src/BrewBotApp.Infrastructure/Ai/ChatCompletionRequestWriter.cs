using System.Text.Json;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>
/// Serializes bounded nonstreaming Chat Completions v1 requests for discovery and turn steps.
/// Token preflight is a conservative estimate only; actual provider usage is settled independently.
/// </summary>
internal static class ChatCompletionRequestWriter
{
    private const int maxRequestBytes = 128 * 1024;
    private const long baseTokenOverhead = 512L;
    private const long perItemTokenOverhead = 64L;
    private const string selectDomainToolName = "select_domain";
    private const string selectDomainDescription =
        "Select one offered domain to open for this turn.";
    private const string selectDomainParameterDescription = "Name of the offered domain to open.";

    public static byte[] WriteDiscovery(
        InventoryDomainDiscoveryRequest request,
        string model,
        int maxCompletionTokens
    )
    {
        if (request is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidRequest
            );
        }

        ValidateCommon(model, maxCompletionTokens, request.RemainingTokenBudget, request.UserText);
        var domains = ValidateDomains(request.AvailableDomains);
        var contextJson = SerializeOptionalContext(request.Context);
        var userJson = SerializeDiscoveryUserContent(request.UserText, domains, contextJson);
        var hasTools = domains.Length > 0;
        var itemCount = 2L + (hasTools ? 1L : 0L);

        return BuildWithBudgetPreflight(
            maxCompletionTokens,
            request.RemainingTokenBudget,
            itemCount,
            outputCap => SerializeDiscoveryEnvelope(model, outputCap, userJson, domains, hasTools)
        );
    }

    public static byte[] WriteStep(
        InventoryTurnModelRequest request,
        string model,
        int maxCompletionTokens
    )
    {
        if (request is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidRequest
            );
        }

        ValidateCommon(model, maxCompletionTokens, request.RemainingTokenBudget, request.UserText);
        var tools = ChatCompletionToolSchemaMapper.ValidateAndPrepareTools(request.AvailableTools);
        var observations = ChatCompletionObservationReplayBuilder.ValidateAndPrepareObservations(
            request.ToolObservations
        );
        var contextJson = SerializeOptionalContext(request.Context);
        var userJson = SerializeStepUserContent(request.UserText, contextJson);
        var itemCount = 2L + ((long)observations.Length * 2L) + tools.Length;

        return BuildWithBudgetPreflight(
            maxCompletionTokens,
            request.RemainingTokenBudget,
            itemCount,
            outputCap => SerializeStepEnvelope(model, outputCap, userJson, observations, tools)
        );
    }

    private static byte[] BuildWithBudgetPreflight(
        int maxCompletionTokens,
        int remainingTokenBudget,
        long messageAndToolCount,
        Func<int, byte[]> serializeCandidate
    )
    {
        var initialOutputCap = Math.Min(maxCompletionTokens, remainingTokenBudget);
        var candidateBytes = serializeCandidate(initialOutputCap);
        if (candidateBytes.Length > ChatCompletionRequestWriter.maxRequestBytes)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrRequestTooLarge
            );
        }

        // Conservative preflight estimate only; actual usage is settled independently.
        var estimatedInputTokens =
            (long)candidateBytes.Length
            + ChatCompletionRequestWriter.baseTokenOverhead
            + (ChatCompletionRequestWriter.perItemTokenOverhead * messageAndToolCount);

        var remainingForOutput = (long)remainingTokenBudget - estimatedInputTokens;
        if (remainingForOutput < 1L)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrBudgetExceeded
            );
        }

        var finalOutputCap = (int)Math.Min((long)maxCompletionTokens, remainingForOutput);
        if (finalOutputCap == initialOutputCap)
        {
            return candidateBytes;
        }

        var finalBytes = serializeCandidate(finalOutputCap);
        if (finalBytes.Length > ChatCompletionRequestWriter.maxRequestBytes)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrRequestTooLarge
            );
        }

        return finalBytes;
    }

    private static void ValidateCommon(
        string model,
        int maxCompletionTokens,
        int remainingTokenBudget,
        string userText
    )
    {
        if (!ChatCompletionRequestJsonHelpers.IsValidIdentifier(model))
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidModel
            );
        }

        if (maxCompletionTokens <= 0 || remainingTokenBudget <= 0)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidBudget
            );
        }

        if (!ChatCompletionRequestJsonHelpers.IsValidNonBlankText(userText))
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidRequest
            );
        }
    }

    private static ValidatedDomain[] ValidateDomains(
        IReadOnlyList<InventoryDomainDescriptor> availableDomains
    )
    {
        if (availableDomains is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidDomains
            );
        }

        if (availableDomains.Count == 0)
        {
            return Array.Empty<ValidatedDomain>();
        }

        var result = new ValidatedDomain[availableDomains.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < availableDomains.Count; i++)
        {
            var descriptor = availableDomains[i];
            if (
                descriptor is null
                || !ChatCompletionRequestJsonHelpers.IsValidIdentifier(descriptor.Name)
                || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(descriptor.Purpose)
                || !seen.Add(descriptor.Name)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidDomains
                );
            }

            result[i] = new ValidatedDomain(descriptor.Name, descriptor.Purpose);
        }

        return result;
    }

    private static string? SerializeOptionalContext(InventoryTurnModelContext? context)
    {
        if (context is null)
        {
            return null;
        }

        return context switch
        {
            KnownIngredientModelContext known => SerializeIngredientContext(
                "knownIngredient",
                known.Ingredient
            ),
            SelectedPackageModelContext package => SerializeSelectedPackageContext(
                package.SelectedPackageId
            ),
            PendingReceiptClarificationModelContext pending => SerializeIngredientContext(
                "pendingReceiptClarification",
                pending.Ingredient
            ),
            _ => throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidContext
            ),
        };
    }

    private static string SerializeIngredientContext(
        string kind,
        InventoryKnownIngredient? ingredient
    )
    {
        if (
            ingredient is null
            || ingredient.CanonicalIngredientId == Guid.Empty
            || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(ingredient.Name)
            || (
                ingredient.IngredientKind is not null
                && !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(ingredient.IngredientKind)
            )
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidContext
            );
        }

        return ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("kind", kind);
            writer.WriteStartObject("ingredient");
            writer.WriteString(
                "canonicalIngredientId",
                ingredient.CanonicalIngredientId.ToString("D")
            );
            if (ingredient.IngredientKind is not null)
            {
                writer.WriteString("ingredientKind", ingredient.IngredientKind);
            }

            writer.WriteString("name", ingredient.Name);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    private static string SerializeSelectedPackageContext(Guid selectedPackageId)
    {
        if (selectedPackageId == Guid.Empty)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidContext
            );
        }

        return ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("kind", "selectedPackage");
            writer.WriteString("selectedPackageId", selectedPackageId.ToString("D"));
            writer.WriteEndObject();
        });
    }

    private static string SerializeDiscoveryUserContent(
        string userText,
        ValidatedDomain[] domains,
        string? contextJson
    ) =>
        ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("userText", userText);
            writer.WriteStartArray("availableDomains");
            foreach (var domain in domains)
            {
                writer.WriteStartObject();
                writer.WriteString("name", domain.Name);
                writer.WriteString("purpose", domain.Purpose);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            if (contextJson is not null)
            {
                writer.WritePropertyName("context");
                writer.WriteRawValue(contextJson, skipInputValidation: true);
            }

            writer.WriteEndObject();
        });

    private static string SerializeStepUserContent(string userText, string? contextJson) =>
        ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("userText", userText);
            if (contextJson is not null)
            {
                writer.WritePropertyName("context");
                writer.WriteRawValue(contextJson, skipInputValidation: true);
            }

            writer.WriteEndObject();
        });

    private static byte[] SerializeDiscoveryEnvelope(
        string model,
        int maxCompletionTokens,
        string userContentJson,
        ValidatedDomain[] domains,
        bool hasTools
    ) =>
        ChatCompletionRequestJsonHelpers.WriteJsonBytes(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteStartArray("messages");
            WriteSystemMessage(writer, ChatCompletionRequestPrompts.DiscoverySystemPrompt);
            WriteUserMessage(writer, userContentJson);
            writer.WriteEndArray();
            WriteCommonEnvelopeTail(writer, maxCompletionTokens, hasTools);
            if (hasTools)
            {
                writer.WriteStartArray("tools");
                WriteSelectDomainTool(writer, domains);
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        });

    private static byte[] SerializeStepEnvelope(
        string model,
        int maxCompletionTokens,
        string userContentJson,
        ChatCompletionObservationReplayBuilder.PreparedObservation[] observations,
        ChatCompletionToolSchemaMapper.PreparedTool[] tools
    )
    {
        var hasTools = tools.Length > 0;
        return ChatCompletionRequestJsonHelpers.WriteJsonBytes(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteStartArray("messages");
            WriteSystemMessage(writer, ChatCompletionRequestPrompts.StepSystemPrompt);
            WriteUserMessage(writer, userContentJson);
            foreach (var observation in observations)
            {
                ChatCompletionObservationReplayBuilder.WriteObservationPair(writer, observation);
            }

            writer.WriteEndArray();
            WriteCommonEnvelopeTail(writer, maxCompletionTokens, hasTools);
            if (hasTools)
            {
                writer.WriteStartArray("tools");
                foreach (var tool in tools)
                {
                    writer.WriteStartObject();
                    writer.WriteString("type", "function");
                    writer.WriteStartObject("function");
                    writer.WriteString("name", tool.Name);
                    writer.WriteString("description", tool.Description);
                    writer.WritePropertyName("parameters");
                    writer.WriteRawValue(tool.ParametersJson, skipInputValidation: true);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        });
    }

    private static void WriteCommonEnvelopeTail(
        Utf8JsonWriter writer,
        int maxCompletionTokens,
        bool hasTools
    )
    {
        writer.WriteBoolean("stream", false);
        writer.WriteBoolean("store", false);
        writer.WriteNumber("n", 1);
        writer.WriteNumber("max_completion_tokens", maxCompletionTokens);
        if (hasTools)
        {
            writer.WriteString("tool_choice", "auto");
            writer.WriteBoolean("parallel_tool_calls", false);
        }
    }

    private static void WriteSystemMessage(Utf8JsonWriter writer, string prompt)
    {
        writer.WriteStartObject();
        writer.WriteString("role", "system");
        writer.WriteString("content", prompt);
        writer.WriteEndObject();
    }

    private static void WriteUserMessage(Utf8JsonWriter writer, string userContentJson)
    {
        writer.WriteStartObject();
        writer.WriteString("role", "user");
        writer.WriteString("content", userContentJson);
        writer.WriteEndObject();
    }

    private static void WriteSelectDomainTool(Utf8JsonWriter writer, ValidatedDomain[] domains)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "function");
        writer.WriteStartObject("function");
        writer.WriteString("name", ChatCompletionRequestWriter.selectDomainToolName);
        writer.WriteString("description", ChatCompletionRequestWriter.selectDomainDescription);
        writer.WriteStartObject("parameters");
        writer.WriteString("type", "object");
        writer.WriteStartObject("properties");
        writer.WriteStartObject("domain");
        writer.WriteString("type", "string");
        writer.WriteString(
            "description",
            ChatCompletionRequestWriter.selectDomainParameterDescription
        );
        writer.WriteStartArray("enum");
        foreach (var domain in domains)
        {
            writer.WriteStringValue(domain.Name);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteStartArray("required");
        writer.WriteStringValue("domain");
        writer.WriteEndArray();
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private sealed record ValidatedDomain(string Name, string Purpose);
}
