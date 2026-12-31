using System.Text.Json;
using BrewBotApp.Application.Communication.Tools.Binding;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>Validates and maps dynamic <see cref="ToolDefinition"/> schemas into deterministic JSON Schema payloads.</summary>
internal static class ChatCompletionToolSchemaMapper
{
    private static readonly HashSet<string> allowedPropertyTypes = new(StringComparer.Ordinal)
    {
        "string",
        "integer",
        "number",
        "boolean",
        "array",
    };

    public static PreparedTool[] ValidateAndPrepareTools(IReadOnlyList<ToolDefinition> definitions)
    {
        if (definitions is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (definitions.Count == 0)
        {
            return Array.Empty<PreparedTool>();
        }

        var result = new PreparedTool[definitions.Count];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < definitions.Count; i++)
        {
            var definition = definitions[i];
            if (
                definition is null
                || !ChatCompletionRequestJsonHelpers.IsValidIdentifier(definition.Name)
                || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(definition.Description)
                || definition.Parameters is null
                || !seenNames.Add(definition.Name)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidTools
                );
            }

            var parametersJson = ChatCompletionRequestJsonHelpers.WriteJsonString(writer =>
                WriteObjectSchema(writer, definition.Parameters)
            );
            result[i] = new PreparedTool(definition.Name, definition.Description, parametersJson);
        }

        return result;
    }

    private static void WriteObjectSchema(Utf8JsonWriter writer, ToolObjectSchema schema)
    {
        if (
            !string.Equals(schema.Type, "object", StringComparison.Ordinal)
            || schema.Properties is null
            || schema.Required is null
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        var propertyNames = new List<string>(schema.Properties.Count);
        var propertySet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in schema.Properties)
        {
            if (
                !ChatCompletionRequestJsonHelpers.IsValidIdentifier(entry.Key)
                || entry.Value is null
                || !propertySet.Add(entry.Key)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidTools
                );
            }

            propertyNames.Add(entry.Key);
        }

        propertyNames.Sort(StringComparer.Ordinal);

        var seenRequired = new HashSet<string>(StringComparer.Ordinal);
        var requiredList = new List<string>(schema.Required.Count);
        foreach (var requiredName in schema.Required)
        {
            if (
                !ChatCompletionRequestJsonHelpers.IsValidIdentifier(requiredName)
                || !propertySet.Contains(requiredName)
                || !seenRequired.Add(requiredName)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidTools
                );
            }

            requiredList.Add(requiredName);
        }

        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WriteStartObject("properties");
        foreach (var name in propertyNames)
        {
            writer.WritePropertyName(name);
            WritePropertySchema(writer, schema.Properties[name]);
        }

        writer.WriteEndObject();
        writer.WriteStartArray("required");
        foreach (var requiredName in requiredList)
        {
            writer.WriteStringValue(requiredName);
        }

        writer.WriteEndArray();
        writer.WriteBoolean("additionalProperties", schema.AdditionalProperties);
        writer.WriteEndObject();
    }

    private static void WritePropertySchema(Utf8JsonWriter writer, ToolPropertySchema property)
    {
        if (
            property.Type is null
            || !ChatCompletionToolSchemaMapper.allowedPropertyTypes.Contains(property.Type)
            || !ChatCompletionRequestJsonHelpers.IsValidNonBlankText(property.Description)
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        var isNumeric =
            string.Equals(property.Type, "integer", StringComparison.Ordinal)
            || string.Equals(property.Type, "number", StringComparison.Ordinal);
        var isArray = string.Equals(property.Type, "array", StringComparison.Ordinal);

        if (isArray && property.ItemObjectSchema is null)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (!isArray && (property.ItemObjectSchema is not null || property.MaxItems.HasValue))
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (property.MaxItems.HasValue && property.MaxItems.Value < 0)
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (
            !isNumeric
            && (
                property.Minimum.HasValue
                || property.Maximum.HasValue
                || property.ExclusiveMinimumZero
            )
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (
            property.Minimum.HasValue
            && property.Maximum.HasValue
            && property.Minimum.Value > property.Maximum.Value
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        if (
            property.Format is not null
            && !ChatCompletionRequestJsonHelpers.IsValidIdentifier(property.Format)
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        var enumSet = ValidateEnumValues(property);

        writer.WriteStartObject();
        if (property.Nullable)
        {
            writer.WriteStartArray("type");
            writer.WriteStringValue(property.Type);
            writer.WriteStringValue("null");
            writer.WriteEndArray();
        }
        else
        {
            writer.WriteString("type", property.Type);
        }

        writer.WriteString("description", property.Description);

        if (property.EnumValues is not null)
        {
            writer.WriteStartArray("enum");
            foreach (var enumValue in property.EnumValues)
            {
                writer.WriteStringValue(enumValue);
            }

            if (property.Nullable)
            {
                writer.WriteNullValue();
            }

            writer.WriteEndArray();
        }

        if (property.Format is not null)
        {
            writer.WriteString("format", property.Format);
        }

        if (property.Minimum.HasValue)
        {
            writer.WriteNumber("minimum", property.Minimum.Value);
        }

        if (property.Maximum.HasValue)
        {
            writer.WriteNumber("maximum", property.Maximum.Value);
        }

        if (property.ExclusiveMinimumZero)
        {
            writer.WriteNumber("exclusiveMinimum", 0);
        }

        if (isArray)
        {
            if (property.MaxItems.HasValue)
            {
                writer.WriteNumber("maxItems", property.MaxItems.Value);
            }

            writer.WritePropertyName("items");
            WriteObjectSchema(writer, property.ItemObjectSchema!);
        }

        if (property.DefaultValue is not null)
        {
            WriteValidatedDefaultValue(writer, property.Type, property.DefaultValue, enumSet);
        }

        writer.WriteEndObject();
    }

    private static HashSet<string>? ValidateEnumValues(ToolPropertySchema property)
    {
        if (property.EnumValues is null)
        {
            return null;
        }

        if (
            !string.Equals(property.Type, "string", StringComparison.Ordinal)
            || property.EnumValues.Count == 0
        )
        {
            throw new ChatCompletionRequestException(
                ChatCompletionRequestJsonHelpers.ErrInvalidTools
            );
        }

        var enumSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var enumValue in property.EnumValues)
        {
            if (
                enumValue is null
                || ChatCompletionRequestJsonHelpers.HasUnpairedSurrogate(enumValue)
                || !enumSet.Add(enumValue)
            )
            {
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidTools
                );
            }
        }

        return enumSet;
    }

    private static void WriteValidatedDefaultValue(
        Utf8JsonWriter writer,
        string propertyType,
        object defaultValue,
        HashSet<string>? enumSet
    )
    {
        switch (propertyType)
        {
            case "boolean" when defaultValue is bool boolVal:
                writer.WriteBoolean("default", boolVal);
                return;
            case "integer" when defaultValue is int intVal:
                writer.WriteNumber("default", intVal);
                return;
            case "integer" when defaultValue is long longVal:
                writer.WriteNumber("default", longVal);
                return;
            case "number" when defaultValue is int intNum:
                writer.WriteNumber("default", intNum);
                return;
            case "number" when defaultValue is long longNum:
                writer.WriteNumber("default", longNum);
                return;
            case "number" when defaultValue is decimal decNum:
                writer.WriteNumber("default", decNum);
                return;
            case "string"
                when defaultValue is string strVal
                    && !ChatCompletionRequestJsonHelpers.HasUnpairedSurrogate(strVal)
                    && (enumSet is null || enumSet.Contains(strVal)):
                writer.WriteString("default", strVal);
                return;
            default:
                throw new ChatCompletionRequestException(
                    ChatCompletionRequestJsonHelpers.ErrInvalidTools
                );
        }
    }

    internal sealed record PreparedTool(string Name, string Description, string ParametersJson);
}
