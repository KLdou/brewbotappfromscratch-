using System.Globalization;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryReceiptJournalSerializer
{
    public const int MaxArgumentsJsonUtf8Bytes = 16384;
    public const int MaxReceiptResultJsonUtf8Bytes = 16384;
    public const int MaxCommandErrorJsonUtf8Bytes = 4096;

    private static readonly string[] argumentKeys =
    [
        "originalName",
        "amount",
        "unit",
        "canonicalIngredientId",
        "ingredientKind",
        "purchasedOn",
    ];

    private static readonly string[] receiptResultKeys =
    [
        "operationId",
        "inventoryItemId",
        "inventoryTransactionId",
        "receivedAmount",
        "unit",
        "committedAt",
        "wasReplayed",
    ];

    private static readonly string[] commandErrorKeys = ["kind", "field"];

    public static string SerializeArguments(InventoryReceiptArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ValidateNonBlankNoNull(arguments.OriginalName, nameof(arguments.OriginalName));
        ValidateNonBlankNoNull(arguments.Unit, nameof(arguments.Unit));

        if (arguments.CanonicalIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "CanonicalIngredientId must be null or a non-empty Guid.",
                nameof(arguments)
            );
        }

        if (arguments.IngredientKind is not null)
        {
            ValidateNonBlankNoNull(arguments.IngredientKind, nameof(arguments.IngredientKind));
        }

        var json = WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("originalName", arguments.OriginalName);
            writer.WriteString(
                "amount",
                arguments.Amount.ToString("G", CultureInfo.InvariantCulture)
            );
            writer.WriteString("unit", arguments.Unit);
            if (arguments.CanonicalIngredientId.HasValue)
            {
                writer.WriteString(
                    "canonicalIngredientId",
                    arguments.CanonicalIngredientId.Value.ToString("D")
                );
            }
            else
            {
                writer.WriteNull("canonicalIngredientId");
            }

            if (arguments.IngredientKind is not null)
            {
                writer.WriteString("ingredientKind", arguments.IngredientKind);
            }
            else
            {
                writer.WriteNull("ingredientKind");
            }

            if (arguments.PurchasedOn.HasValue)
            {
                writer.WriteString(
                    "purchasedOn",
                    arguments.PurchasedOn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                );
            }
            else
            {
                writer.WriteNull("purchasedOn");
            }

            writer.WriteEndObject();
        });

        EnsureByteLimit(json, MaxArgumentsJsonUtf8Bytes, "arguments_json");
        return json;
    }

    public static InventoryReceiptArguments DeserializeArguments(string json)
    {
        EnsureByteLimit(json, MaxArgumentsJsonUtf8Bytes, "arguments_json", isRead: true);
        using var document = ParseObjectWithExactKeys(json, argumentKeys, "arguments_json");
        var root = document.RootElement;

        var originalName = ReadNonBlankString(root, "originalName", "arguments_json");
        var amount = ReadDecimalString(root, "amount", "arguments_json");
        var unit = ReadNonBlankString(root, "unit", "arguments_json");
        var canonicalIngredientId = ReadOptionalNonEmptyGuid(
            root,
            "canonicalIngredientId",
            "arguments_json"
        );
        var ingredientKind = ReadOptionalNonBlankString(root, "ingredientKind", "arguments_json");
        var purchasedOn = ReadOptionalDateOnly(root, "purchasedOn", "arguments_json");

        return new InventoryReceiptArguments(
            OriginalName: originalName,
            Amount: amount,
            Unit: unit,
            CanonicalIngredientId: canonicalIngredientId,
            IngredientKind: ingredientKind,
            PurchasedOn: purchasedOn
        );
    }

    public static string SerializeReceiptResult(RecordInventoryReceiptResult receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        if (receipt.OperationId == Guid.Empty)
        {
            throw new ArgumentException("OperationId must be non-empty.", nameof(receipt));
        }

        if (receipt.InventoryItemId == Guid.Empty)
        {
            throw new ArgumentException("InventoryItemId must be non-empty.", nameof(receipt));
        }

        if (receipt.InventoryTransactionId == Guid.Empty)
        {
            throw new ArgumentException(
                "InventoryTransactionId must be non-empty.",
                nameof(receipt)
            );
        }

        ValidateNonBlankNoNull(receipt.Unit, nameof(receipt.Unit));

        var json = WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("operationId", receipt.OperationId.ToString("D"));
            writer.WriteString("inventoryItemId", receipt.InventoryItemId.ToString("D"));
            writer.WriteString(
                "inventoryTransactionId",
                receipt.InventoryTransactionId.ToString("D")
            );
            writer.WriteString(
                "receivedAmount",
                receipt.ReceivedAmount.ToString("G", CultureInfo.InvariantCulture)
            );
            writer.WriteString("unit", receipt.Unit);
            writer.WriteString(
                "committedAt",
                receipt.CommittedAt.ToString("O", CultureInfo.InvariantCulture)
            );
            writer.WriteBoolean("wasReplayed", receipt.WasReplayed);
            writer.WriteEndObject();
        });

        EnsureByteLimit(json, MaxReceiptResultJsonUtf8Bytes, "receipt_result_json");
        return json;
    }

    public static RecordInventoryReceiptResult DeserializeReceiptResult(string json)
    {
        EnsureByteLimit(json, MaxReceiptResultJsonUtf8Bytes, "receipt_result_json", isRead: true);
        using var document = ParseObjectWithExactKeys(
            json,
            receiptResultKeys,
            "receipt_result_json"
        );
        var root = document.RootElement;

        var operationId = ReadNonEmptyGuid(root, "operationId", "receipt_result_json");
        var inventoryItemId = ReadNonEmptyGuid(root, "inventoryItemId", "receipt_result_json");
        var inventoryTransactionId = ReadNonEmptyGuid(
            root,
            "inventoryTransactionId",
            "receipt_result_json"
        );
        var receivedAmount = ReadDecimalString(root, "receivedAmount", "receipt_result_json");
        var unit = ReadNonBlankString(root, "unit", "receipt_result_json");
        var committedAt = ReadDateTimeOffset(root, "committedAt", "receipt_result_json");
        var wasReplayed = ReadBoolean(root, "wasReplayed", "receipt_result_json");

        return new RecordInventoryReceiptResult(
            OperationId: operationId,
            InventoryItemId: inventoryItemId,
            InventoryTransactionId: inventoryTransactionId,
            ReceivedAmount: receivedAmount,
            Unit: unit,
            CommittedAt: committedAt,
            WasReplayed: wasReplayed
        );
    }

    public static string SerializeCommandError(CommandError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (!Enum.IsDefined(error.Kind))
        {
            throw new ArgumentOutOfRangeException(
                nameof(error),
                "CommandError.Kind must be a defined CommandFailureKind value."
            );
        }

        if (error.Field is not null)
        {
            ValidateNonBlankNoNull(error.Field, nameof(error.Field));
        }

        var json = WriteJson(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("kind", error.Kind.ToString());
            if (error.Field is not null)
            {
                writer.WriteString("field", error.Field);
            }
            else
            {
                writer.WriteNull("field");
            }

            writer.WriteEndObject();
        });

        EnsureByteLimit(json, MaxCommandErrorJsonUtf8Bytes, "command_error_json");
        return json;
    }

    public static CommandError DeserializeCommandError(string json)
    {
        EnsureByteLimit(json, MaxCommandErrorJsonUtf8Bytes, "command_error_json", isRead: true);
        using var document = ParseObjectWithExactKeys(json, commandErrorKeys, "command_error_json");
        var root = document.RootElement;

        var kindText = ReadNonBlankString(root, "kind", "command_error_json");
        if (
            !Enum.TryParse<CommandFailureKind>(kindText, ignoreCase: false, out var kind)
            || !Enum.IsDefined(kind)
            || !string.Equals(kind.ToString(), kindText, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                "Persisted command_error_json has an invalid CommandFailureKind value."
            );
        }

        var field = ReadOptionalNonBlankString(root, "field", "command_error_json");
        return new CommandError(kind, field);
    }

    private static string WriteJson(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static JsonDocument ParseObjectWithExactKeys(
        string json,
        string[] expectedKeys,
        string fieldName
    )
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException($"Persisted {fieldName} must not be empty.");
        }

        if (!IsValidUtf16(json))
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName} contains malformed UTF-16."
            );
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 4,
                }
            );
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Persisted {fieldName} is not valid JSON.", ex);
        }

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new InvalidOperationException($"Persisted {fieldName} must be a JSON object.");
        }

        var expectedSet = new HashSet<string>(expectedKeys, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            var propertyName = property.Name;
            if (!expectedSet.Contains(propertyName) || !seen.Add(propertyName))
            {
                document.Dispose();
                throw new InvalidOperationException(
                    $"Persisted {fieldName} contains unexpected or duplicate property."
                );
            }
        }

        if (seen.Count != expectedSet.Count)
        {
            document.Dispose();
            throw new InvalidOperationException(
                $"Persisted {fieldName} is missing required properties."
            );
        }

        return document;
    }

    private static string ReadNonBlankString(JsonElement root, string property, string fieldName)
    {
        var element = root.GetProperty(property);
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a string."
            );
        }

        var value = element.GetString();
        if (
            string.IsNullOrWhiteSpace(value)
            || value.Contains('\0', StringComparison.Ordinal)
            || !IsValidUtf16(value)
        )
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be non-blank valid UTF-16 without NUL characters."
            );
        }

        return value;
    }

    private static string? ReadOptionalNonBlankString(
        JsonElement root,
        string property,
        string fieldName
    )
    {
        var element = root.GetProperty(property);
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return ReadNonBlankString(root, property, fieldName);
    }

    private static decimal ReadDecimalString(JsonElement root, string property, string fieldName)
    {
        var text = ReadNonBlankString(root, property, fieldName);
        if (
            !decimal.TryParse(
                text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value
            )
            || !string.Equals(
                value.ToString("G", CultureInfo.InvariantCulture),
                text,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a valid canonical decimal string."
            );
        }

        return value;
    }

    private static Guid ReadNonEmptyGuid(JsonElement root, string property, string fieldName)
    {
        var text = ReadNonBlankString(root, property, fieldName);
        if (!Guid.TryParseExact(text, "D", out var value) || value == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a non-empty UUID."
            );
        }

        return value;
    }

    private static Guid? ReadOptionalNonEmptyGuid(
        JsonElement root,
        string property,
        string fieldName
    )
    {
        var element = root.GetProperty(property);
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return ReadNonEmptyGuid(root, property, fieldName);
    }

    private static DateOnly? ReadOptionalDateOnly(
        JsonElement root,
        string property,
        string fieldName
    )
    {
        var element = root.GetProperty(property);
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = ReadNonBlankString(root, property, fieldName);
        if (
            !DateOnly.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var value
            )
        )
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a valid ISO date."
            );
        }

        return value;
    }

    private static DateTimeOffset ReadDateTimeOffset(
        JsonElement root,
        string property,
        string fieldName
    )
    {
        var text = ReadNonBlankString(root, property, fieldName);
        if (
            !DateTimeOffset.TryParseExact(
                text,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var value
            )
        )
        {
            throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a valid roundtrip ISO-8601 timestamp."
            );
        }

        return value;
    }

    private static bool ReadBoolean(JsonElement root, string property, string fieldName)
    {
        var element = root.GetProperty(property);
        return element.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidOperationException(
                $"Persisted {fieldName}.{property} must be a boolean."
            ),
        };
    }

    private static void ValidateNonBlankNoNull(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"{paramName} must be non-blank and contain no NUL characters.",
                paramName
            );
        }

        if (!IsValidUtf16(value))
        {
            throw new ArgumentException($"{paramName} must be valid UTF-16.", paramName);
        }
    }

    private static bool IsValidUtf16(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(ch))
            {
                return false;
            }
        }

        return true;
    }

    private static void EnsureByteLimit(
        string json,
        int maxUtf8Bytes,
        string fieldName,
        bool isRead = false
    )
    {
        if (Encoding.UTF8.GetByteCount(json) > maxUtf8Bytes)
        {
            if (isRead)
            {
                throw new InvalidOperationException(
                    $"Persisted {fieldName} exceeds the maximum size of {maxUtf8Bytes} UTF-8 bytes."
                );
            }

            throw new ArgumentException(
                $"Serialized {fieldName} exceeds the maximum size of {maxUtf8Bytes} UTF-8 bytes.",
                fieldName
            );
        }
    }
}
