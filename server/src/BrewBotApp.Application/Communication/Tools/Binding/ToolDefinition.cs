namespace BrewBotApp.Application.Communication.Tools.Binding;

public sealed record ToolDefinition(
    string Name,
    string Group,
    string Description,
    bool IsMutation,
    ToolObjectSchema Parameters
);

public sealed record ToolObjectSchema(
    IReadOnlyDictionary<string, ToolPropertySchema> Properties,
    IReadOnlyList<string> Required,
    bool AdditionalProperties = false,
    string Type = "object"
);

public sealed record ToolPropertySchema(
    string Type,
    string Description,
    bool Nullable = false,
    object? DefaultValue = null,
    IReadOnlyList<string>? EnumValues = null,
    string? Format = null,
    int? Minimum = null,
    int? Maximum = null,
    bool ExclusiveMinimumZero = false,
    int? MaxItems = null,
    ToolObjectSchema? ItemObjectSchema = null
);
