using System.Text.Json;
using System.Text.Unicode;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Reads a single bounded nonstreaming Chat Completions v1 response.</summary>
internal static class ChatCompletionResponseReader
{
    private const int maxResponseBytes = 128 * 1024;
    private const int maxJsonDepth = 32;
    private const string expectedObjectName = "chat.completion";
    private const string selectDomainToolName = "select_domain";

    private const string errStreamUnreadable = "Model response stream is unreadable.";
    private const string errStreamReadFailed = "Model response failed during stream read.";
    private const string errEmptyResponse = "Model response is empty.";
    private const string errResponseTooLarge = "Model response exceeds the maximum allowed size.";
    private const string errInvalidUtf8 = "Model response contains invalid UTF-8.";
    private const string errInvalidJson = "Model response contains invalid JSON.";
    private const string errInvalidEnvelope = "Model response envelope is invalid.";
    private const string errErrorPayload = "Model response contains an error payload.";
    private const string errInvalidUsage = "Model response usage is invalid.";

    private static readonly JsonDocumentOptions strictJsonOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = ChatCompletionResponseReader.maxJsonDepth,
    };

    public static async Task<InventoryDomainDiscoveryResult> ReadDiscoveryAsync(
        Stream body,
        CancellationToken cancellationToken = default
    )
    {
        var envelope = await ReadEnvelopeAsync(body, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (envelope.FinalText is not null)
        {
            return new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: envelope.FinalText,
                Usage: envelope.Usage
            );
        }

        string? selectedDomain = null;
        if (
            envelope.Proposal is not null
            && string.Equals(
                envelope.Proposal.ToolName,
                ChatCompletionResponseReader.selectDomainToolName,
                StringComparison.Ordinal
            )
            && envelope.Proposal.ArgumentsJson is not null
            && TryParseSelectDomainArguments(envelope.Proposal.ArgumentsJson, out var parsedDomain)
        )
        {
            selectedDomain = parsedDomain;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return new InventoryDomainDiscoveryResult(
            SelectedDomain: selectedDomain,
            FinalText: null,
            Usage: envelope.Usage
        );
    }

    public static async Task<InventoryTurnModelStepResult> ReadStepAsync(
        Stream body,
        CancellationToken cancellationToken = default
    )
    {
        var envelope = await ReadEnvelopeAsync(body, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        return new InventoryTurnModelStepResult(
            Proposal: envelope.Proposal,
            FinalText: envelope.FinalText,
            Usage: envelope.Usage
        );
    }

    private static async Task<ParsedEnvelope> ReadEnvelopeAsync(
        Stream body,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(body);
        cancellationToken.ThrowIfCancellationRequested();

        byte[] buffer;
        var totalRead = 0;

        try
        {
            if (!body.CanRead)
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errStreamUnreadable
                );
            }

            buffer = new byte[ChatCompletionResponseReader.maxResponseBytes + 1];
            while (totalRead <= ChatCompletionResponseReader.maxResponseBytes)
            {
                var remaining = buffer.Length - totalRead;
                var bytesRead = await body.ReadAsync(
                        buffer.AsMemory(totalRead, remaining),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                if (bytesRead == 0)
                {
                    break;
                }

                if (bytesRead < 0 || bytesRead > remaining)
                {
                    throw new ChatCompletionResponseException(
                        ChatCompletionResponseReader.errStreamReadFailed
                    );
                }

                totalRead += bytesRead;
            }
        }
        catch (ChatCompletionResponseException)
        {
            throw;
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ChatCompletionResponseException(
                ChatCompletionResponseReader.errStreamReadFailed
            );
        }

        if (totalRead == 0)
        {
            throw new ChatCompletionResponseException(
                ChatCompletionResponseReader.errEmptyResponse
            );
        }

        if (totalRead > ChatCompletionResponseReader.maxResponseBytes)
        {
            throw new ChatCompletionResponseException(
                ChatCompletionResponseReader.errResponseTooLarge
            );
        }

        var boundedPayload = buffer.AsMemory(0, totalRead);
        if (!Utf8.IsValid(boundedPayload.Span))
        {
            throw new ChatCompletionResponseException(ChatCompletionResponseReader.errInvalidUtf8);
        }

        var envelope = ParseEnvelope(boundedPayload);
        cancellationToken.ThrowIfCancellationRequested();
        return envelope;
    }

    private static ParsedEnvelope ParseEnvelope(ReadOnlyMemory<byte> utf8Bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(
                utf8Bytes,
                ChatCompletionResponseReader.strictJsonOptions
            );
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errInvalidJson
                );
            }

            ValidateElement(root);

            if (
                root.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind != JsonValueKind.Null
            )
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errErrorPayload
                );
            }

            if (
                root.TryGetProperty("object", out var objectElement)
                && (
                    objectElement.ValueKind != JsonValueKind.String
                    || !string.Equals(
                        objectElement.GetString(),
                        ChatCompletionResponseReader.expectedObjectName,
                        StringComparison.Ordinal
                    )
                )
            )
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errInvalidEnvelope
                );
            }

            if (
                !root.TryGetProperty("choices", out var choicesElement)
                || choicesElement.ValueKind != JsonValueKind.Array
            )
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errInvalidEnvelope
                );
            }

            if (!root.TryGetProperty("usage", out var usageElement))
            {
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errInvalidUsage
                );
            }

            var usage = ParseUsage(usageElement);
            var choice =
                choicesElement.GetArrayLength() == 1 ? ParseChoice(choicesElement[0]) : null;
            return choice is not null
                ? new ParsedEnvelope(choice.Proposal, choice.FinalText, usage)
                : new ParsedEnvelope(null, null, usage);
        }
        catch (ChatCompletionResponseException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new ChatCompletionResponseException(ChatCompletionResponseReader.errInvalidJson);
        }
    }

    private static InventoryTokenUsage ParseUsage(JsonElement usageElement)
    {
        if (
            usageElement.ValueKind != JsonValueKind.Object
            || !TryGetStrictNonNegativeInt32Property(usageElement, "prompt_tokens", out var prompt)
            || prompt <= 0
            || !TryGetStrictNonNegativeInt32Property(
                usageElement,
                "completion_tokens",
                out var completion
            )
            || !TryGetStrictNonNegativeInt64Property(usageElement, "total_tokens", out var total)
            || total != (long)prompt + completion
        )
        {
            throw new ChatCompletionResponseException(ChatCompletionResponseReader.errInvalidUsage);
        }

        return new InventoryTokenUsage(prompt, completion, InventoryTokenUsageKind.Actual);
    }

    private static ParsedChoice? ParseChoice(JsonElement choiceElement)
    {
        if (
            choiceElement.ValueKind != JsonValueKind.Object
            || !TryGetStrictNonNegativeInt32Property(choiceElement, "index", out var index)
            || index != 0
            || !TryGetStringProperty(choiceElement, "finish_reason", out var finishReason)
            || !choiceElement.TryGetProperty("message", out var messageElement)
            || messageElement.ValueKind != JsonValueKind.Object
            || !TryGetStringProperty(messageElement, "role", out var role)
            || !string.Equals(role, "assistant", StringComparison.Ordinal)
            || HasNonNullProperty(messageElement, "refusal")
            || HasNonNullProperty(messageElement, "audio")
            || HasNonNullProperty(messageElement, "function_call")
        )
        {
            return null;
        }

        if (string.Equals(finishReason, "stop", StringComparison.Ordinal))
        {
            return
                TryGetNonBlankStringProperty(messageElement, "content", out var content)
                && IsAbsentNullOrEmptyArray(messageElement, "tool_calls")
                ? new ParsedChoice(null, content)
                : null;
        }

        if (string.Equals(finishReason, "tool_calls", StringComparison.Ordinal))
        {
            return
                IsAbsentNullOrEmptyString(messageElement, "content")
                && TryParseSingleToolCall(messageElement, out var proposal)
                ? new ParsedChoice(proposal, null)
                : null;
        }

        return null;
    }

    private static bool TryParseSingleToolCall(
        JsonElement messageElement,
        out InventoryToolCallProposal? proposal
    )
    {
        proposal = null;

        if (
            !messageElement.TryGetProperty("tool_calls", out var toolCallsElement)
            || toolCallsElement.ValueKind != JsonValueKind.Array
            || toolCallsElement.GetArrayLength() != 1
        )
        {
            return false;
        }

        var callElement = toolCallsElement[0];
        if (
            callElement.ValueKind != JsonValueKind.Object
            || !TryGetStringProperty(callElement, "type", out var callType)
            || !string.Equals(callType, "function", StringComparison.Ordinal)
            || !TryGetNonBlankStringProperty(callElement, "id", out var callId)
            || !callElement.TryGetProperty("function", out var functionElement)
            || functionElement.ValueKind != JsonValueKind.Object
            || !TryGetNonBlankStringProperty(functionElement, "name", out var functionName)
            || !TryGetNonBlankStringProperty(functionElement, "arguments", out var argumentsJson)
        )
        {
            return false;
        }

        proposal = new InventoryToolCallProposal(callId, functionName, argumentsJson);
        return true;
    }

    private static bool TryParseSelectDomainArguments(string argumentsJson, out string domain)
    {
        domain = string.Empty;

        if (HasUnpairedSurrogate(argumentsJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(
                argumentsJson,
                ChatCompletionResponseReader.strictJsonOptions
            );
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            ValidateElement(root);

            string? domainValue = null;
            var propertyCount = 0;
            foreach (var property in root.EnumerateObject())
            {
                propertyCount++;
                if (
                    propertyCount > 1
                    || !string.Equals(property.Name, "domain", StringComparison.Ordinal)
                    || property.Value.ValueKind != JsonValueKind.String
                )
                {
                    return false;
                }

                domainValue = property.Value.GetString();
            }

            if (propertyCount != 1 || string.IsNullOrWhiteSpace(domainValue))
            {
                return false;
            }

            domain = domainValue;
            return true;
        }
        catch (Exception ex)
            when (ex
                    is JsonException
                        or InvalidOperationException
                        or ChatCompletionResponseException
            )
        {
            return false;
        }
    }

    private static void ValidateElement(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var seenProperties = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    ValidateStrictString(property.Name);
                    if (!seenProperties.Add(property.Name))
                    {
                        throw new ChatCompletionResponseException(
                            ChatCompletionResponseReader.errInvalidJson
                        );
                    }

                    ValidateElement(property.Value);
                }

                return;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    ValidateElement(item);
                }

                return;

            case JsonValueKind.String:
                ValidateStrictString(element.GetString());
                return;

            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
                return;

            default:
                throw new ChatCompletionResponseException(
                    ChatCompletionResponseReader.errInvalidJson
                );
        }
    }

    private static void ValidateStrictString(string? value)
    {
        if (value is null || HasUnpairedSurrogate(value))
        {
            throw new ChatCompletionResponseException(ChatCompletionResponseReader.errInvalidJson);
        }
    }

    private static bool HasUnpairedSurrogate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                {
                    return true;
                }

                i++;
            }
            else if (char.IsLowSurrogate(ch))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasNonNullProperty(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out var value) && value.ValueKind != JsonValueKind.Null;

    private static bool IsAbsentNullOrEmptyArray(JsonElement obj, string propertyName) =>
        !obj.TryGetProperty(propertyName, out var value)
        || value.ValueKind == JsonValueKind.Null
        || (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0);

    private static bool IsAbsentNullOrEmptyString(JsonElement obj, string propertyName) =>
        !obj.TryGetProperty(propertyName, out var value)
        || value.ValueKind == JsonValueKind.Null
        || (value.ValueKind == JsonValueKind.String && value.GetString()?.Length == 0);

    private static bool TryGetStringProperty(JsonElement obj, string propertyName, out string value)
    {
        value = string.Empty;
        if (
            !obj.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.String
        )
        {
            return false;
        }

        var text = element.GetString();
        if (text is null)
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool TryGetNonBlankStringProperty(
        JsonElement obj,
        string propertyName,
        out string value
    )
    {
        if (
            TryGetStringProperty(obj, propertyName, out var text)
            && !string.IsNullOrWhiteSpace(text)
        )
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryGetStrictNonNegativeInt32Property(
        JsonElement obj,
        string propertyName,
        out int value
    )
    {
        value = 0;
        if (!obj.TryGetProperty(propertyName, out var element) || !IsNonNegativeJsonNumber(element))
        {
            return false;
        }

        return element.TryGetInt32(out value) && value >= 0;
    }

    private static bool TryGetStrictNonNegativeInt64Property(
        JsonElement obj,
        string propertyName,
        out long value
    )
    {
        value = 0;
        if (!obj.TryGetProperty(propertyName, out var element) || !IsNonNegativeJsonNumber(element))
        {
            return false;
        }

        return element.TryGetInt64(out value) && value >= 0;
    }

    private static bool IsNonNegativeJsonNumber(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        var raw = element.GetRawText();
        return raw.Length > 0 && raw[0] != '-';
    }

    private sealed record ParsedEnvelope(
        InventoryToolCallProposal? Proposal,
        string? FinalText,
        InventoryTokenUsage Usage
    );

    private sealed record ParsedChoice(InventoryToolCallProposal? Proposal, string? FinalText);
}
