using System.Collections.ObjectModel;

namespace BrewBotApp.Application.Communication.Tools.Binding;

internal static class InventoryToolDefinitions
{
    internal const string InventoryGroupName = "inventory";
    internal const int MaxIngredientFilters = 100;
    internal const int DefaultOffset = 0;
    internal const int DefaultLimit = 50;
    internal const int MinLimit = 1;
    internal const int MaxLimit = 200;

    private static readonly IReadOnlyList<string> allowedIngredientKindsList = Array.AsReadOnly([
        "Malt",
        "Hop",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    ]);

    internal static readonly HashSet<string> AllowedIngredientKinds = new(
        allowedIngredientKindsList,
        StringComparer.Ordinal
    );

    private static readonly ToolDefinition getDetailedDefinition = BuildGetDetailedDefinition();
    private static readonly ToolDefinition listPackageHistoryDefinition =
        BuildListPackageHistoryDefinition();
    private static readonly ToolDefinition recordReceiptDefinition = BuildRecordReceiptDefinition();

    private static readonly IReadOnlyList<ToolDefinition> emptyDefinitions =
        Array.Empty<ToolDefinition>();

    private static readonly IReadOnlyList<ToolDefinition> readOnlyDefinitions = Array.AsReadOnly([
        getDetailedDefinition,
        listPackageHistoryDefinition,
    ]);

    private static readonly IReadOnlyList<ToolDefinition> readWriteDefinitions = Array.AsReadOnly([
        getDetailedDefinition,
        listPackageHistoryDefinition,
        recordReceiptDefinition,
    ]);

    public static IReadOnlyList<ToolDefinition> GetDefinitions(InventoryToolPolicy policy)
    {
        if (!policy.InventoryGroupEnabled)
        {
            return emptyDefinitions;
        }

        return policy.MutationsPermitted ? readWriteDefinitions : readOnlyDefinitions;
    }

    private static ToolDefinition BuildGetDetailedDefinition()
    {
        var ingredientItemSchema = new ToolObjectSchema(
            Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                {
                    ["ingredientKind"] = new ToolPropertySchema(
                        Type: "string",
                        Description: "Canonical or stored ingredient kind.",
                        Nullable: true,
                        EnumValues: allowedIngredientKindsList
                    ),
                    ["canonicalIngredientId"] = new ToolPropertySchema(
                        Type: "string",
                        Description: "Exact canonical ingredient UUID.",
                        Nullable: true,
                        Format: "uuid"
                    ),
                }
            ),
            Required: Array.Empty<string>(),
            AdditionalProperties: false
        );

        return new ToolDefinition(
            Name: InventoryToolNames.GetDetailed,
            Group: InventoryGroupName,
            Description: "Get detailed physical inventory balances for the current user.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                    {
                        ["ingredients"] = new ToolPropertySchema(
                            Type: "array",
                            Description: "Optional list of ingredient filters (OR across items, AND within each item).",
                            Nullable: true,
                            DefaultValue: null,
                            MaxItems: MaxIngredientFilters,
                            ItemObjectSchema: ingredientItemSchema
                        ),
                        ["includeArchived"] = new ToolPropertySchema(
                            Type: "boolean",
                            Description: "Include archived inventory items.",
                            DefaultValue: false
                        ),
                        ["includeEmpty"] = new ToolPropertySchema(
                            Type: "boolean",
                            Description: "Include empty inventory items.",
                            DefaultValue: false
                        ),
                        ["offset"] = new ToolPropertySchema(
                            Type: "integer",
                            Description: "Zero-based pagination offset.",
                            DefaultValue: DefaultOffset,
                            Minimum: 0,
                            Maximum: int.MaxValue
                        ),
                        ["limit"] = new ToolPropertySchema(
                            Type: "integer",
                            Description: "Maximum number of rows to return.",
                            DefaultValue: DefaultLimit,
                            Minimum: MinLimit,
                            Maximum: MaxLimit
                        ),
                    }
                ),
                Required: Array.Empty<string>(),
                AdditionalProperties: false
            )
        );
    }

    private static ToolDefinition BuildListPackageHistoryDefinition()
    {
        return new ToolDefinition(
            Name: InventoryToolNames.ListPackageHistory,
            Group: InventoryGroupName,
            Description: "List movement history entries for a single physical inventory package.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                    {
                        ["packageId"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Physical inventory package UUID.",
                            Format: "uuid"
                        ),
                        ["includeArchived"] = new ToolPropertySchema(
                            Type: "boolean",
                            Description: "Allow reading history of an archived package.",
                            DefaultValue: false
                        ),
                        ["offset"] = new ToolPropertySchema(
                            Type: "integer",
                            Description: "Zero-based pagination offset.",
                            DefaultValue: DefaultOffset,
                            Minimum: 0,
                            Maximum: int.MaxValue
                        ),
                        ["limit"] = new ToolPropertySchema(
                            Type: "integer",
                            Description: "Maximum number of history entries to return.",
                            DefaultValue: DefaultLimit,
                            Minimum: MinLimit,
                            Maximum: MaxLimit
                        ),
                    }
                ),
                Required: Array.AsReadOnly(["packageId"]),
                AdditionalProperties: false
            )
        );
    }

    private static ToolDefinition BuildRecordReceiptDefinition()
    {
        return new ToolDefinition(
            Name: InventoryToolNames.RecordReceipt,
            Group: InventoryGroupName,
            Description: "Record a standalone inventory receipt for a physical ingredient package.",
            IsMutation: true,
            Parameters: new ToolObjectSchema(
                Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                    {
                        ["originalName"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Original package or ingredient name."
                        ),
                        ["amount"] = new ToolPropertySchema(
                            Type: "number",
                            Description: "Positive received amount in the specified unit.",
                            ExclusiveMinimumZero: true
                        ),
                        ["unit"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Measurement unit for the received amount."
                        ),
                        ["canonicalIngredientId"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Optional canonical ingredient UUID.",
                            Nullable: true,
                            DefaultValue: null,
                            Format: "uuid"
                        ),
                        ["ingredientKind"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Optional ingredient kind.",
                            Nullable: true,
                            DefaultValue: null
                        ),
                        ["purchasedOn"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Optional purchase date (yyyy-MM-dd).",
                            Nullable: true,
                            DefaultValue: null,
                            Format: "date"
                        ),
                    }
                ),
                Required: Array.AsReadOnly(["originalName", "amount", "unit"]),
                AdditionalProperties: false
            )
        );
    }
}
