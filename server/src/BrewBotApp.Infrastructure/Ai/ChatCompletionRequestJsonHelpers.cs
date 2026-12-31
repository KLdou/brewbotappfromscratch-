using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Shared sanitized error messages, JSON encoding, and primitive validation helpers for request serialization.</summary>
internal static class ChatCompletionRequestJsonHelpers
{
    public const string ErrInvalidRequest = "Model request input is invalid.";
    public const string ErrInvalidModel = "Model identifier is invalid.";
    public const string ErrInvalidBudget = "Model request token budget is invalid.";
    public const string ErrBudgetExceeded = "Model request exceeds remaining token budget.";
    public const string ErrRequestTooLarge = "Model request exceeds the maximum allowed size.";
    public const string ErrInvalidDomains = "Model request domain list is invalid.";
    public const string ErrInvalidContext = "Model request context is invalid.";
    public const string ErrInvalidTools = "Model request tool definitions are invalid.";
    public const string ErrInvalidObservations = "Model request tool observations are invalid.";

    private static readonly JsonWriterOptions compactJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = false,
    };

    public static bool IsValidIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || HasUnpairedSurrogate(value))
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsValidNonBlankText(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !HasUnpairedSurrogate(value);

    public static bool HasUnpairedSurrogate(string value)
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

    public static byte[] WriteJsonBytes(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using var writer = new Utf8JsonWriter(
            buffer,
            ChatCompletionRequestJsonHelpers.compactJsonOptions
        );
        write(writer);
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    public static string WriteJsonString(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using var writer = new Utf8JsonWriter(
            buffer,
            ChatCompletionRequestJsonHelpers.compactJsonOptions
        );
        write(writer);
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
