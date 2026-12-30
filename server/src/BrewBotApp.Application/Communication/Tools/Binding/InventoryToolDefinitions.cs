using System.Collections.ObjectModel;

namespace BrewBotApp.Application.Communication.Tools.Binding;

internal static class InventoryToolDefinitions
{
    internal const string InventoryGroupName = "inventory";
    internal const string CanonicalGroupName = "canonical";
    internal const int MaxIngredientFilters = 100;
    internal const int MinSearchTextLength = 1;
    internal const int MaxSearchTextLength = 200;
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

    private static readonly ToolObjectSchema ingredientItemSchema = BuildIngredientItemSchema();
    private static readonly ToolPropertySchema ingredientsPropertySchema =
        BuildIngredientsPropertySchema();
    private static readonly ToolPropertySchema offsetPropertySchema = new(
        Type: "integer",
        Description: "Zero-based pagination offset.",
        DefaultValue: DefaultOffset,
        Minimum: 0,
        Maximum: int.MaxValue
    );
    private static readonly ToolPropertySchema limitPropertySchema = new(
        Type: "integer",
        Description: "Maximum number of rows to return.",
        DefaultValue: DefaultLimit,
        Minimum: MinLimit,
        Maximum: MaxLimit
    );

    private static readonly ToolDefinition getDetailedDefinition = BuildGetDetailedDefinition();
    private static readonly ToolDefinition listPackageHistoryDefinition =
        BuildListPackageHistoryDefinition();
    private static readonly ToolDefinition recordReceiptDefinition = BuildRecordReceiptDefinition();
    private static readonly ToolDefinition canonicalSearchIngredientsDefinition =
        BuildCanonicalSearchIngredientsDefinition();

    private static readonly IReadOnlyList<ToolDefinition> emptyDefinitions =
        Array.Empty<ToolDefinition>();

    private static readonly IReadOnlyList<ToolDefinition> detailedOnlyDefinitions =
        Array.AsReadOnly([getDetailedDefinition]);

    private static readonly IReadOnlyList<ToolDefinition> canonicalOnlyDefinitions =
        Array.AsReadOnly([canonicalSearchIngredientsDefinition]);

    private static readonly IReadOnlyList<ToolDefinition> readOnlyDefinitions = Array.AsReadOnly([
        getDetailedDefinition,
        listPackageHistoryDefinition,
    ]);

    private static readonly IReadOnlyList<ToolDefinition> readOnlyWithCanonicalDefinitions =
        Array.AsReadOnly([
            getDetailedDefinition,
            listPackageHistoryDefinition,
            canonicalSearchIngredientsDefinition,
        ]);

    private static readonly IReadOnlyList<ToolDefinition> readWriteDefinitions = Array.AsReadOnly([
        getDetailedDefinition,
        listPackageHistoryDefinition,
        recordReceiptDefinition,
    ]);

    private static readonly IReadOnlyList<ToolDefinition> readWriteWithCanonicalDefinitions =
        Array.AsReadOnly([
            getDetailedDefinition,
            listPackageHistoryDefinition,
            recordReceiptDefinition,
            canonicalSearchIngredientsDefinition,
        ]);

    public static IReadOnlyList<ToolDefinition> GetDefinitions(InventoryToolPolicy policy)
    {
        if (policy.RestrictToDetailedRead)
        {
            return policy.InventoryGroupEnabled ? detailedOnlyDefinitions : emptyDefinitions;
        }

        if (!policy.InventoryGroupEnabled)
        {
            return policy.CanonicalGroupEnabled ? canonicalOnlyDefinitions : emptyDefinitions;
        }

        if (policy.CanonicalGroupEnabled)
        {
            return policy.MutationsPermitted
                ? readWriteWithCanonicalDefinitions
                : readOnlyWithCanonicalDefinitions;
        }

        return policy.MutationsPermitted ? readWriteDefinitions : readOnlyDefinitions;
    }

    private static ToolObjectSchema BuildIngredientItemSchema() =>
        new(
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

    private static ToolPropertySchema BuildIngredientsPropertySchema() =>
        new(
            Type: "array",
            Description: "Optional list of ingredient filters (OR across items, AND within each item).",
            Nullable: true,
            DefaultValue: null,
            MaxItems: MaxIngredientFilters,
            ItemObjectSchema: ingredientItemSchema
        );

    private static ToolDefinition BuildGetDetailedDefinition()
    {
        return new ToolDefinition(
            Name: InventoryToolNames.GetDetailed,
            Group: InventoryGroupName,
            Description: "Get detailed physical inventory balances for the current user.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                    {
                        ["ingredients"] = ingredientsPropertySchema,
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
                        ["offset"] = offsetPropertySchema,
                        ["limit"] = limitPropertySchema,
                    }
                ),
                Required: Array.Empty<string>(),
                AdditionalProperties: false
            )
        );
    }

    private static ToolDefinition BuildCanonicalSearchIngredientsDefinition()
    {
        return new ToolDefinition(
            Name: InventoryToolNames.CanonicalSearchIngredients,
            Group: CanonicalGroupName,
            Description: "Search canonical ingredients by exact case-insensitive name or alias.",
            IsMutation: false,
            Parameters: new ToolObjectSchema(
                Properties: new ReadOnlyDictionary<string, ToolPropertySchema>(
                    new Dictionary<string, ToolPropertySchema>(StringComparer.Ordinal)
                    {
                        ["text"] = new ToolPropertySchema(
                            Type: "string",
                            Description: "Exact ingredient name or alias to search (1..200 UTF-16 code units after trimming)."
                        ),
                        ["ingredients"] = ingredientsPropertySchema,
                        ["includeInactive"] = new ToolPropertySchema(
                            Type: "boolean",
                            Description: "Include inactive canonical ingredients.",
                            DefaultValue: false
                        ),
                        ["offset"] = offsetPropertySchema,
                        ["limit"] = limitPropertySchema,
                    }
                ),
                Required: Array.AsReadOnly(["text"]),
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
                        ["offset"] = offsetPropertySchema,
                        ["limit"] = limitPropertySchema,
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
