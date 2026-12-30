using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Tools.Binding;

public sealed class InventoryToolBindingTests
{
    private static readonly InventoryToolPolicy disabledPolicy = new(
        InventoryGroupEnabled: false,
        MutationsPermitted: false
    );

    private static readonly InventoryToolPolicy disabledWithMutationFlagPolicy = new(
        InventoryGroupEnabled: false,
        MutationsPermitted: true
    );

    private static readonly InventoryToolPolicy readOnlyPolicy = new(
        InventoryGroupEnabled: true,
        MutationsPermitted: false
    );

    private static readonly InventoryToolPolicy readWritePolicy = new(
        InventoryGroupEnabled: true,
        MutationsPermitted: true
    );

    private static readonly Guid sampleCanonicalId1 = Guid.Parse(
        "11111111-1111-1111-1111-111111111111"
    );

    private static readonly Guid sampleCanonicalId2 = Guid.Parse(
        "22222222-2222-2222-2222-222222222222"
    );

    private static readonly Guid samplePackageId = Guid.Parse(
        "33333333-3333-3333-3333-333333333333"
    );

    private readonly IInventoryToolBinder binder = new InventoryToolBinder();

    [Fact]
    public void DiscoverTools_ReturnsExpectedDefinitionsPerPolicy_AndDoesNotLeakBetweenCalls()
    {
        Assert.Empty(this.binder.DiscoverTools(disabledPolicy));
        Assert.Empty(this.binder.DiscoverTools(disabledWithMutationFlagPolicy));

        var readWriteTools = this.binder.DiscoverTools(readWritePolicy);
        Assert.Equal(
            [
                InventoryToolNames.GetDetailed,
                InventoryToolNames.ListPackageHistory,
                InventoryToolNames.RecordReceipt,
            ],
            readWriteTools.Select(tool => tool.Name).ToArray()
        );

        // Repeated discoveries in a different turn cannot expand a narrower policy.
        var readOnlyTools = this.binder.DiscoverTools(readOnlyPolicy);
        Assert.Equal(
            [InventoryToolNames.GetDetailed, InventoryToolNames.ListPackageHistory],
            readOnlyTools.Select(tool => tool.Name).ToArray()
        );
        Assert.All(readOnlyTools, tool => Assert.False(tool.IsMutation));

        Assert.Empty(this.binder.DiscoverTools(disabledPolicy));
    }

    [Fact]
    public void Bind_RejectsToolsOmittedByPolicy_UnknownNames_AndWrongCase()
    {
        var disabledDetailed = this.binder.Bind(
            disabledPolicy,
            InventoryToolNames.GetDetailed,
            "{}"
        );
        AssertFailure(disabledDetailed, InventoryToolBindingErrorCode.ToolNotAvailable);

        var readOnlyReceipt = this.binder.Bind(
            readOnlyPolicy,
            InventoryToolNames.RecordReceipt,
            """{"originalName":"Pilsner","amount":5,"unit":"kg"}"""
        );
        AssertFailure(readOnlyReceipt, InventoryToolBindingErrorCode.ToolNotAvailable);

        var wrongCase = this.binder.Bind(readOnlyPolicy, "Inventory_Get_Detailed", "{}");
        AssertFailure(wrongCase, InventoryToolBindingErrorCode.ToolNotAvailable);

        var unknownTool = this.binder.Bind(readWritePolicy, "inventory_delete_all", "{}");
        AssertFailure(unknownTool, InventoryToolBindingErrorCode.ToolNotAvailable);

        var nullTool = this.binder.Bind(readWritePolicy, null, "{}");
        AssertFailure(nullTool, InventoryToolBindingErrorCode.ToolNotAvailable);
    }

    [Theory]
    [InlineData(null, InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("   ", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("{", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("{}{}", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("{} 123", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData("""{"limit":10,}""", InventoryToolBindingErrorCode.InvalidJson)]
    [InlineData(
        """{"ingredients":[{"ingredientKind":"\u123"}]}""",
        InventoryToolBindingErrorCode.InvalidJson
    )]
    [InlineData(
        """{"ingredients":[{"ingredientKind":"\uD800"}]}""",
        InventoryToolBindingErrorCode.InvalidJson
    )]
    [InlineData("null", InventoryToolBindingErrorCode.InvalidRootType)]
    [InlineData("[]", InventoryToolBindingErrorCode.InvalidRootType)]
    [InlineData("42", InventoryToolBindingErrorCode.InvalidRootType)]
    [InlineData("\"hello\"", InventoryToolBindingErrorCode.InvalidRootType)]
    [InlineData("true", InventoryToolBindingErrorCode.InvalidRootType)]
    public void Bind_RejectsInvalidJsonAndNonObjectRoots_WithoutEchoingPayload(
        string? argumentsJson,
        InventoryToolBindingErrorCode expectedCode
    )
    {
        var result = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.GetDetailed,
            argumentsJson
        );
        AssertFailure(result, expectedCode);
        if (!string.IsNullOrWhiteSpace(argumentsJson) && argumentsJson.Length > 3)
        {
            Assert.DoesNotContain(
                argumentsJson,
                result.Error!.Message,
                StringComparison.OrdinalIgnoreCase
            );
        }
    }

    [Theory]
    [InlineData("""{"userId":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("""{"idempotencyKey":"secret-key-123"}""")]
    [InlineData("""{"rights":["admin"]}""")]
    [InlineData("""{"confirm":true}""")]
    [InlineData("""{"Limit":10}""")]
    [InlineData("""{"unknownField":"secret-payload"}""")]
    [InlineData("""{"ingredients":[{"ingredientKind":"Hop","extra":"bad"}]}""")]
    public void Bind_RejectsUnknownWrongCaseAndTrustedFieldInjection_WithoutEchoingPayload(
        string argumentsJson
    )
    {
        var result = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.GetDetailed,
            argumentsJson
        );
        AssertFailure(result, InventoryToolBindingErrorCode.UnknownProperty);
        Assert.DoesNotContain("secret-key-123", result.Error!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-payload", result.Error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"limit":10,"limit":20}""")]
    [InlineData("""{"limit":10,"\u006cimit":20}""")]
    [InlineData("""{"ingredients":[{"ingredientKind":"Hop","\u0069ngredientKind":"Malt"}]}""")]
    public void Bind_RejectsDuplicateKeysIncludingEscapedEquivalents(string argumentsJson)
    {
        var result = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.GetDetailed,
            argumentsJson
        );
        AssertFailure(result, InventoryToolBindingErrorCode.DuplicateProperty);
    }

    [Fact]
    public void Bind_GetDetailed_AppliesDefaultsAndAllowsAbsentNullAndEmptyIngredients()
    {
        var absent = this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, "{}");
        var absentCall = Assert.IsType<BoundInventoryGetDetailedCall>(AssertSuccess(absent));
        Assert.Equal(new InventoryDetailedQuery(null, false, false, 0, 50), absentCall.Query);

        var nullIngredients = this.binder.Bind(
            readOnlyPolicy,
            InventoryToolNames.GetDetailed,
            """{"ingredients":null}"""
        );
        var nullCall = Assert.IsType<BoundInventoryGetDetailedCall>(AssertSuccess(nullIngredients));
        Assert.Null(nullCall.Query.Ingredients);

        var emptyIngredients = this.binder.Bind(
            readOnlyPolicy,
            InventoryToolNames.GetDetailed,
            """{"ingredients":[]}"""
        );
        var emptyCall = Assert.IsType<BoundInventoryGetDetailedCall>(
            AssertSuccess(emptyIngredients)
        );
        Assert.NotNull(emptyCall.Query.Ingredients);
        Assert.Empty(emptyCall.Query.Ingredients);
    }

    [Fact]
    public void Bind_GetDetailed_PreservesIngredientFiltersOrderBothFieldsAndFlags()
    {
        var json = $$"""
            {
              "ingredients": [
                { "ingredientKind": "Hop", "canonicalIngredientId": "{{sampleCanonicalId1}}" },
                { "canonicalIngredientId": "{{sampleCanonicalId2}}" },
                { "ingredientKind": "Malt" }
              ],
              "includeArchived": true,
              "includeEmpty": true,
              "offset": 2147483647,
              "limit": 200
            }
            """;

        var result = this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, json);
        var call = Assert.IsType<BoundInventoryGetDetailedCall>(AssertSuccess(result));

        Assert.True(call.Query.IncludeArchived);
        Assert.True(call.Query.IncludeEmpty);
        Assert.Equal(int.MaxValue, call.Query.Offset);
        Assert.Equal(200, call.Query.Limit);
        Assert.NotNull(call.Query.Ingredients);
        Assert.Equal(3, call.Query.Ingredients!.Count);
        Assert.Equal(new IngredientIdentity("Hop", sampleCanonicalId1), call.Query.Ingredients[0]);
        Assert.Equal(new IngredientIdentity(null, sampleCanonicalId2), call.Query.Ingredients[1]);
        Assert.Equal(new IngredientIdentity("Malt", null), call.Query.Ingredients[2]);
    }

    [Fact]
    public void Bind_GetDetailed_RejectsInvalidIngredientFiltersAndBounds()
    {
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[null]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyType
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[{}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[{"ingredientKind":null,"canonicalIngredientId":null}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[{"ingredientKind":"hop"}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[{"canonicalIngredientId":"00000000-0000-0000-0000-000000000000"}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"ingredients":[{"canonicalIngredientId":"not-a-guid"}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );

        var items101 = string.Join(",", Enumerable.Repeat("""{"ingredientKind":"Hop"}""", 101));
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                $$"""{"ingredients":[{{items101}}]}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );

        AssertFailure(
            this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, """{"offset":-1}"""),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"offset":2147483648}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, """{"limit":0}"""),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, """{"limit":201}"""),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(readOnlyPolicy, InventoryToolNames.GetDetailed, """{"limit":"50"}"""),
            InventoryToolBindingErrorCode.InvalidPropertyType
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.GetDetailed,
                """{"includeEmpty":null}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyType
        );
    }

    [Fact]
    public void Bind_ListPackageHistory_AppliesDefaultsAndRejectsMissingOrInvalidFields()
    {
        var valid = this.binder.Bind(
            readOnlyPolicy,
            InventoryToolNames.ListPackageHistory,
            $$"""{"packageId":"{{samplePackageId}}"}"""
        );
        var call = Assert.IsType<BoundInventoryListPackageHistoryCall>(AssertSuccess(valid));
        Assert.Equal(new InventoryPackageHistoryQuery(samplePackageId, false, 0, 50), call.Query);

        var minLimit = this.binder.Bind(
            readOnlyPolicy,
            InventoryToolNames.ListPackageHistory,
            $$"""{"packageId":"{{samplePackageId}}","includeArchived":true,"offset":0,"limit":1}"""
        );
        var minLimitCall = Assert.IsType<BoundInventoryListPackageHistoryCall>(
            AssertSuccess(minLimit)
        );
        Assert.Equal(
            new InventoryPackageHistoryQuery(samplePackageId, true, 0, 1),
            minLimitCall.Query
        );

        AssertFailure(
            this.binder.Bind(readOnlyPolicy, InventoryToolNames.ListPackageHistory, "{}"),
            InventoryToolBindingErrorCode.MissingRequiredProperty
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.ListPackageHistory,
                """{"packageId":"00000000-0000-0000-0000-000000000000"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.ListPackageHistory,
                $$"""{"canonicalIngredientId":"{{sampleCanonicalId1}}"}"""
            ),
            InventoryToolBindingErrorCode.UnknownProperty
        );
        AssertFailure(
            this.binder.Bind(
                readOnlyPolicy,
                InventoryToolNames.ListPackageHistory,
                $$"""{"packageId":"{{samplePackageId}}","includeEmpty":true}"""
            ),
            InventoryToolBindingErrorCode.UnknownProperty
        );
    }

    [Fact]
    public void Bind_RecordReceipt_PreservesOriginalValuesAndParsesExactCalendarDay()
    {
        var json = $$"""
            {
              "originalName": "  Weyermann Pilsner (2026) - Lot #4!  ",
              "amount": 12.345678,
              "unit": " KG ",
              "canonicalIngredientId": "{{sampleCanonicalId1}}",
              "ingredientKind": "malt",
              "purchasedOn": "2026-12-30"
            }
            """;

        var result = this.binder.Bind(readWritePolicy, InventoryToolNames.RecordReceipt, json);
        var call = Assert.IsType<BoundInventoryRecordReceiptCall>(AssertSuccess(result));

        Assert.Equal(
            new InventoryReceiptArguments(
                OriginalName: "  Weyermann Pilsner (2026) - Lot #4!  ",
                Amount: 12.345678m,
                Unit: " KG ",
                CanonicalIngredientId: sampleCanonicalId1,
                IngredientKind: "malt",
                PurchasedOn: new DateOnly(2026, 12, 30)
            ),
            call.Arguments
        );
    }

    [Fact]
    public void Bind_RecordReceipt_RejectsMissingBlankInvalidAmountRoundingAndInvalidDate()
    {
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"amount":5,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.MissingRequiredProperty
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"   ","amount":5,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":5,"unit":"  "}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":"5","unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyType
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":0,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":-1.5,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":99999999999999999999999999999999,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":1.00000000000000000000000000005,"unit":"kg"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":5,"unit":"kg","purchasedOn":"2026-02-30"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
        AssertFailure(
            this.binder.Bind(
                readWritePolicy,
                InventoryToolNames.RecordReceipt,
                """{"originalName":"Pilsner","amount":5,"unit":"kg","purchasedOn":"2026-12-30T10:00:00Z"}"""
            ),
            InventoryToolBindingErrorCode.InvalidPropertyValue
        );
    }

    [Fact]
    public void DiscoverTools_MetadataMatchesAcceptedFieldsAndExcludesTrustedFieldsRecursively()
    {
        var tools = this.binder.DiscoverTools(readWritePolicy);
        Assert.Equal(3, tools.Count);

        var forbiddenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "userId",
            "ownerId",
            "actorId",
            "idempotencyKey",
            "rights",
            "permissions",
            "canMutateDomain",
            "confirm",
            "authorization",
        };

        foreach (var tool in tools)
        {
            AssertSchemaSafeRecursive(tool.Parameters, forbiddenNames);
        }

        var detailed = tools.Single(t => t.Name == InventoryToolNames.GetDetailed);
        Assert.Equal(
            ["includeArchived", "includeEmpty", "ingredients", "limit", "offset"],
            detailed.Parameters.Properties.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        );
        Assert.Empty(detailed.Parameters.Required);

        var history = tools.Single(t => t.Name == InventoryToolNames.ListPackageHistory);
        Assert.Equal(
            ["includeArchived", "limit", "offset", "packageId"],
            history.Parameters.Properties.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        );
        Assert.Equal(["packageId"], history.Parameters.Required);

        var receipt = tools.Single(t => t.Name == InventoryToolNames.RecordReceipt);
        Assert.Equal(
            [
                "amount",
                "canonicalIngredientId",
                "ingredientKind",
                "originalName",
                "purchasedOn",
                "unit",
            ],
            receipt.Parameters.Properties.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        );
        Assert.Equal(
            ["amount", "originalName", "unit"],
            receipt.Parameters.Required.OrderBy(k => k, StringComparer.Ordinal).ToArray()
        );
    }

    [Fact]
    public void Bind_ParsedValuesRemainUsableAfterBindingCompletes_ForAllThreeTools()
    {
        var detailedResult = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.GetDetailed,
            """{"ingredients":[{"ingredientKind":"Hop"}],"limit":10}"""
        );
        var historyResult = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.ListPackageHistory,
            $$"""{"packageId":"{{samplePackageId}}","offset":5}"""
        );
        var receiptResult = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            """{"originalName":"Cascade","amount":100.25,"unit":"g","purchasedOn":"2026-12-29"}"""
        );

        var detailed = Assert.IsType<BoundInventoryGetDetailedCall>(AssertSuccess(detailedResult));
        var history = Assert.IsType<BoundInventoryListPackageHistoryCall>(
            AssertSuccess(historyResult)
        );
        var receipt = Assert.IsType<BoundInventoryRecordReceiptCall>(AssertSuccess(receiptResult));

        Assert.Equal("Hop", detailed.Query.Ingredients![0].IngredientKind);
        Assert.Equal(samplePackageId, history.Query.PackageId);
        Assert.Equal("Cascade", receipt.Arguments.OriginalName);
        Assert.Equal(100.25m, receipt.Arguments.Amount);
        Assert.Equal(new DateOnly(2026, 12, 29), receipt.Arguments.PurchasedOn);
    }

    [Fact]
    public void Bind_RecordReceipt_RejectsRawIsolatedUtf16Surrogate_AndPreservesValidNonBmpPair()
    {
        var isolatedHighSurrogate = "\uD800";
        var invalidJson =
            "{\"originalName\":\"Pilsner "
            + isolatedHighSurrogate
            + "\",\"amount\":5,\"unit\":\"kg\"}";
        var invalidResult = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            invalidJson
        );
        AssertFailure(invalidResult, InventoryToolBindingErrorCode.InvalidJson);
        Assert.DoesNotContain("Pilsner", invalidResult.Error!.Message, StringComparison.Ordinal);

        var validNonBmp = "\uD83C\uDF7A";
        var validJson =
            "{\"originalName\":\"Pilsner " + validNonBmp + "\",\"amount\":5,\"unit\":\"kg\"}";
        var validResult = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            validJson
        );
        var bound = Assert.IsType<BoundInventoryRecordReceiptCall>(AssertSuccess(validResult));
        Assert.Equal("Pilsner " + validNonBmp, bound.Arguments.OriginalName);
    }

    [Fact]
    public void Bind_RecordReceipt_HandlesBoundedExactDecimalEdgeCases()
    {
        var tenThousandZeros = new string('0', 10_000);

        var exactTrailingZeros = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            $$"""{"originalName":"Pilsner","amount":1.{{tenThousandZeros}},"unit":"kg"}"""
        );
        var exactBound = Assert.IsType<BoundInventoryRecordReceiptCall>(
            AssertSuccess(exactTrailingZeros)
        );
        Assert.Equal(1m, exactBound.Arguments.Amount);

        var roundedTrailingDigit = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            $$"""{"originalName":"Pilsner","amount":1.{{tenThousandZeros}}1,"unit":"kg"}"""
        );
        AssertFailure(roundedTrailingDigit, InventoryToolBindingErrorCode.InvalidPropertyValue);

        var intMinExponent = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            """{"originalName":"Pilsner","amount":1e-2147483648,"unit":"kg"}"""
        );
        AssertFailure(intMinExponent, InventoryToolBindingErrorCode.InvalidPropertyValue);

        var validExponent = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            """{"originalName":"Pilsner","amount":1.25e2,"unit":"kg"}"""
        );
        var exponentBound = Assert.IsType<BoundInventoryRecordReceiptCall>(
            AssertSuccess(validExponent)
        );
        Assert.Equal(125m, exponentBound.Arguments.Amount);

        var decimalMax = this.binder.Bind(
            readWritePolicy,
            InventoryToolNames.RecordReceipt,
            """{"originalName":"Pilsner","amount":79228162514264337593543950335,"unit":"kg"}"""
        );
        var maxBound = Assert.IsType<BoundInventoryRecordReceiptCall>(AssertSuccess(decimalMax));
        Assert.Equal(decimal.MaxValue, maxBound.Arguments.Amount);
    }

    private static void AssertSchemaSafeRecursive(
        ToolObjectSchema schema,
        HashSet<string> forbiddenNames
    )
    {
        Assert.Equal("object", schema.Type);
        Assert.False(schema.AdditionalProperties);
        foreach (var (name, property) in schema.Properties)
        {
            Assert.DoesNotContain(name, forbiddenNames);
            if (property.ItemObjectSchema is not null)
            {
                AssertSchemaSafeRecursive(property.ItemObjectSchema, forbiddenNames);
            }
        }
    }

    private static InventoryBoundToolCall AssertSuccess(InventoryToolBindingResult result)
    {
        Assert.True(result.IsSuccess, result.Error?.Message ?? "Expected binding success.");
        Assert.Null(result.Error);
        Assert.NotNull(result.BoundCall);
        return result.BoundCall!;
    }

    private static void AssertFailure(
        InventoryToolBindingResult result,
        InventoryToolBindingErrorCode expectedCode
    )
    {
        Assert.False(result.IsSuccess);
        Assert.Null(result.BoundCall);
        Assert.NotNull(result.Error);
        Assert.Equal(expectedCode, result.Error!.Code);
    }
}
