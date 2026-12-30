using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Turns;

public sealed class CanonicalInventoryTurnTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );
    private static readonly Guid foreignCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000002"
    );

    [Fact]
    public void PolicyAndControls_DefaultCanonicalGroupDisabled_AndDiscoveryEnforcesBoundaries()
    {
        var binder = new InventoryToolBinder();

        var defaultPolicy = new InventoryToolPolicy(InventoryGroupEnabled: true);
        Assert.False(defaultPolicy.CanonicalGroupEnabled);
        Assert.False(defaultPolicy.RestrictToDetailedRead);

        var defaultControls = new InventoryTurnControls(
            InventoryGroupEnabled: true,
            WritesEnabled: false,
            MutationIdempotencyKey: null,
            MaxModelSteps: 5,
            MaxToolCalls: 5,
            TotalTokenBudget: 500
        );
        Assert.False(defaultControls.CanonicalGroupEnabled);

        Assert.Empty(
            binder.DiscoverTools(
                new InventoryToolPolicy(
                    InventoryGroupEnabled: false,
                    MutationsPermitted: true,
                    CanonicalGroupEnabled: false
                )
            )
        );

        var canonicalOnly = binder.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: false,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true
            )
        );
        var searchDef = Assert.Single(canonicalOnly);
        Assert.Equal(InventoryToolNames.CanonicalSearchIngredients, searchDef.Name);
        Assert.Equal("canonical", searchDef.Group);
        Assert.False(searchDef.IsMutation);
        Assert.False(searchDef.Parameters.AdditionalProperties);
        Assert.Equal(["text"], searchDef.Parameters.Required);
        Assert.Contains("text", searchDef.Parameters.Properties.Keys);
        Assert.Contains("ingredients", searchDef.Parameters.Properties.Keys);
        Assert.Contains("includeInactive", searchDef.Parameters.Properties.Keys);
        Assert.Contains("offset", searchDef.Parameters.Properties.Keys);
        Assert.Contains("limit", searchDef.Parameters.Properties.Keys);
        Assert.DoesNotContain("userId", searchDef.Parameters.Properties.Keys);

        var inventoryOnly = binder.DiscoverTools(
            new InventoryToolPolicy(InventoryGroupEnabled: true, CanonicalGroupEnabled: false)
        );
        Assert.DoesNotContain(
            inventoryOnly,
            d => d.Name == InventoryToolNames.CanonicalSearchIngredients
        );

        var restrictedWithInventory = binder.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: true,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true,
                RestrictToDetailedRead: true
            )
        );
        var detailedOnly = Assert.Single(restrictedWithInventory);
        Assert.Equal(InventoryToolNames.GetDetailed, detailedOnly.Name);

        var restrictedWithoutInventory = binder.DiscoverTools(
            new InventoryToolPolicy(
                InventoryGroupEnabled: false,
                MutationsPermitted: true,
                CanonicalGroupEnabled: true,
                RestrictToDetailedRead: true
            )
        );
        Assert.Empty(restrictedWithoutInventory);
    }

    [Fact]
    public void Bind_CanonicalSearch_NormalizesTextPreservingPunctuationAndValidatesOptions()
    {
        var binder = new InventoryToolBinder();
        var policy = new InventoryToolPolicy(
            InventoryGroupEnabled: false,
            CanonicalGroupEnabled: true
        );

        var valid = binder.Bind(
            policy,
            InventoryToolNames.CanonicalSearchIngredients,
            """{"text":"  Hallertauer Mittelfrüh (DE)  ","ingredients":[{"ingredientKind":"Hop"}],"includeInactive":true,"offset":5,"limit":200}"""
        );
        Assert.True(valid.IsSuccess);
        var bound = Assert.IsType<BoundCanonicalSearchIngredientsCall>(valid.BoundCall);
        Assert.Equal("Hallertauer Mittelfrüh (DE)", bound.Query.Text);
        Assert.True(bound.Query.IncludeInactive);
        Assert.Equal(5, bound.Query.Offset);
        Assert.Equal(200, bound.Query.Limit);
        var filter = Assert.Single(bound.Query.Ingredients!);
        Assert.Equal("Hop", filter.IngredientKind);
        Assert.Null(filter.CanonicalIngredientId);

        var defaults = binder.Bind(
            policy,
            InventoryToolNames.CanonicalSearchIngredients,
            $$"""{"text":"{{new string('a', 200)}}"}"""
        );
        Assert.True(defaults.IsSuccess);
        var defaultBound = Assert.IsType<BoundCanonicalSearchIngredientsCall>(defaults.BoundCall);
        Assert.Equal(200, defaultBound.Query.Text.Length);
        Assert.Null(defaultBound.Query.Ingredients);
        Assert.False(defaultBound.Query.IncludeInactive);
        Assert.Equal(0, defaultBound.Query.Offset);
        Assert.Equal(50, defaultBound.Query.Limit);
    }

    [Theory]
    [InlineData("{}", InventoryToolBindingErrorCode.MissingRequiredProperty, "text")]
    [InlineData("""{"text":""}""", InventoryToolBindingErrorCode.InvalidPropertyValue, "text")]
    [InlineData("""{"text":"   "}""", InventoryToolBindingErrorCode.InvalidPropertyValue, "text")]
    [InlineData(
        """{"text":"Mag\u0000num"}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "text"
    )]
    [InlineData("""{"text":123}""", InventoryToolBindingErrorCode.InvalidPropertyType, "text")]
    [InlineData("""{"text":null}""", InventoryToolBindingErrorCode.InvalidPropertyType, "text")]
    [InlineData(
        """{"text":"Magnum","text":"Saaz"}""",
        InventoryToolBindingErrorCode.DuplicateProperty,
        null
    )]
    [InlineData(
        """{"text":"Magnum","\u0074ext":"Saaz"}""",
        InventoryToolBindingErrorCode.DuplicateProperty,
        null
    )]
    [InlineData(
        """{"text":"Magnum","userId":"11111111-1111-1111-1111-111111111111"}""",
        InventoryToolBindingErrorCode.UnknownProperty,
        null
    )]
    [InlineData(
        """{"text":"Magnum","Text":"Magnum"}""",
        InventoryToolBindingErrorCode.UnknownProperty,
        null
    )]
    [InlineData(
        """{"text":"Magnum","includeInactive":"true"}""",
        InventoryToolBindingErrorCode.InvalidPropertyType,
        "includeInactive"
    )]
    [InlineData(
        """{"text":"Magnum","offset":-1}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "offset"
    )]
    [InlineData(
        """{"text":"Magnum","limit":0}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "limit"
    )]
    [InlineData(
        """{"text":"Magnum","limit":201}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "limit"
    )]
    [InlineData(
        """{"text":"Magnum","ingredients":[{}]}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "ingredients"
    )]
    [InlineData(
        """{"text":"Magnum","ingredients":[{"ingredientKind":"hop"}]}""",
        InventoryToolBindingErrorCode.InvalidPropertyValue,
        "ingredientKind"
    )]
    [InlineData("[]", InventoryToolBindingErrorCode.InvalidRootType, null)]
    [InlineData("""{"text":"Magnum"} trailing""", InventoryToolBindingErrorCode.InvalidJson, null)]
    public void Bind_CanonicalSearch_RejectsInvalidOrUntrustedArguments(
        string json,
        InventoryToolBindingErrorCode expectedCode,
        string? expectedField
    )
    {
        var binder = new InventoryToolBinder();
        var policy = new InventoryToolPolicy(
            InventoryGroupEnabled: false,
            CanonicalGroupEnabled: true
        );

        var result = binder.Bind(policy, InventoryToolNames.CanonicalSearchIngredients, json);

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
        Assert.Equal(expectedCode, result.Error!.Code);
        Assert.Equal(expectedField, result.Error.Field);
    }

    [Fact]
    public void Bind_CanonicalSearch_RejectsTextLongerThan200CodeUnits()
    {
        var binder = new InventoryToolBinder();
        var policy = new InventoryToolPolicy(
            InventoryGroupEnabled: false,
            CanonicalGroupEnabled: true
        );

        var tooLong = $$"""{"text":"{{new string('x', 201)}}"}""";
        var result = binder.Bind(policy, InventoryToolNames.CanonicalSearchIngredients, tooLong);

        Assert.False(result.IsSuccess);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.Error!.Code);
        Assert.Equal("text", result.Error.Field);
    }

    [Fact]
    public async Task HandleAsync_UnresolvedMagnum_ResolvesCanonicalThenReadsDetailedStockAndRepliesWithoutWrite()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        var correlationId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var searchPage = CreateUniquePage(magnumCanonicalId, "Hop", "Magnum");
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(QueryResult<CanonicalIngredientSearchPage>.Success(searchPage));

        var detailedPage = CreateDetailedPage(magnumCanonicalId, 230m, "g", "Magnum");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-search-1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"  Magnum  "}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-stock-1",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(25, 12, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "У вас 230 g хмеля Magnum.",
                Usage: new InventoryTokenUsage(18, 15, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(correlationId: correlationId, text: "Сколько у меня Magnum?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-1",
                canonicalGroupEnabled: true
            ),
            cts.Token
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Equal("У вас 230 g хмеля Magnum.", result.ReplyText);
        Assert.Same(searchPage, result.CanonicalSearchPage);
        Assert.Same(detailedPage, result.DetailedPage);
        Assert.Null(result.CommittedReceipt);
        Assert.Null(result.ClarificationReason);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(2, result.ToolCallsDispatched);

        var searchCall = Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Equal("Magnum", searchCall.Query.Text);
        Assert.Null(searchCall.Query.Ingredients);
        Assert.False(searchCall.Query.IncludeInactive);
        Assert.Equal(0, searchCall.Query.Offset);
        Assert.Equal(50, searchCall.Query.Limit);
        Assert.Equal(cts.Token, searchCall.Token);

        var detailedCall = Assert.Single(harness.Queries.DetailedCalls);
        var detailedFilter = Assert.Single(detailedCall.Query.Ingredients!);
        Assert.Equal(magnumCanonicalId, detailedFilter.CanonicalIngredientId);
        Assert.Null(detailedFilter.IngredientKind);
        Assert.Equal(cts.Token, detailedCall.Token);

        var balance = Assert.Single(result.DetailedPage!.Items);
        Assert.Equal(magnumCanonicalId, balance.Ingredient.CanonicalIngredientId);
        Assert.Equal(230m, balance.Amount);
        Assert.Equal("g", balance.Unit);

        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);

        Assert.Equal(3, harness.Model.RecordedCalls.Count);
        Assert.Contains(
            harness.Model.RecordedCalls[0].Request.AvailableTools,
            t => t.Name == InventoryToolNames.CanonicalSearchIngredients
        );
        var step2Tool = Assert.Single(harness.Model.RecordedCalls[1].Request.AvailableTools);
        Assert.Equal(InventoryToolNames.GetDetailed, step2Tool.Name);
        var step2Observation = Assert.Single(
            harness.Model.RecordedCalls[1].Request.ToolObservations
        );
        var searchObservation = Assert.IsType<CanonicalIngredientSearchToolObservation>(
            step2Observation
        );
        Assert.Equal("call-search-1", searchObservation.CallId);
        Assert.Same(searchPage, searchObservation.Page);

        Assert.Equal(2, harness.Model.RecordedCalls[2].Request.ToolObservations.Count);
        var detailedObservation = Assert.IsType<InventoryDetailedToolObservation>(
            harness.Model.RecordedCalls[2].Request.ToolObservations[1]
        );
        Assert.Equal("call-stock-1", detailedObservation.CallId);
        Assert.Same(detailedPage, detailedObservation.Page);

        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(
            InventoryTurnTraceTool.CanonicalSearchIngredients,
            result.ProposalTrace[0].Tool
        );
        Assert.Equal(InventoryToolProposalOutcome.Accepted, result.ProposalTrace[0].Outcome);
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, result.ProposalTrace[1].Tool);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, result.ProposalTrace[1].Outcome);

        Assert.Equal(2, result.DispatchTrace.Count);
        Assert.Equal(
            InventoryTurnTraceTool.CanonicalSearchIngredients,
            result.DispatchTrace[0].Tool
        );
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, result.DispatchTrace[0].Outcome);
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, result.DispatchTrace[1].Tool);
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, result.DispatchTrace[1].Outcome);
    }

    [Fact]
    public async Task HandleAsync_MatchingResolvedIdAndMatchingKind_AllowsDetailedDispatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    CreateDetailedPage(magnumCanonicalId, 230m, "g", "Magnum")
                )
            );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "d1",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"ingredientKind":"Hop","canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "230 g Magnum",
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько хмеля Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        var call = Assert.Single(harness.Queries.DetailedCalls);
        var filter = Assert.Single(call.Query.Ingredients!);
        Assert.Equal("Hop", filter.IngredientKind);
        Assert.Equal(magnumCanonicalId, filter.CanonicalIngredientId);
    }

    [Theory]
    [MemberData(nameof(ClarificationStopPages))]
    public async Task HandleAsync_NonUniqueOrInvalidSearchResult_StopsWithClarificationAndNoFurtherCalls(
        CanonicalIngredientSearchPage page,
        CanonicalResolutionStopReason expectedReason
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(QueryResult<CanonicalIngredientSearchPage>.Success(page));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "call-search-stop",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(15, 8, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ClarificationRequired, result.Outcome);
        Assert.Equal(expectedReason, result.ClarificationReason);
        Assert.Same(page, result.CanonicalSearchPage);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Single(harness.Model.RecordedCalls);
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    public static TheoryData<
        CanonicalIngredientSearchPage,
        CanonicalResolutionStopReason
    > ClarificationStopPages()
    {
        var magnumCandidate = new CanonicalIngredientCandidate(
            new IngredientIdentity("Hop", magnumCanonicalId),
            "Magnum",
            null,
            null,
            IsActive: true
        );
        var otherCandidate = new CanonicalIngredientCandidate(
            new IngredientIdentity("Hop", foreignCanonicalId),
            "Magnum DE",
            null,
            null,
            IsActive: true
        );
        var query = new CanonicalIngredientSearchQuery("Magnum");

        return new TheoryData<CanonicalIngredientSearchPage, CanonicalResolutionStopReason>
        {
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate],
                    query with
                    {
                        Limit = 1,
                    },
                    TotalRows: 2,
                    HasMore: true,
                    MatchStatus: CanonicalIngredientMatchStatus.Ambiguous
                ),
                CanonicalResolutionStopReason.Ambiguous
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate, otherCandidate],
                    query,
                    TotalRows: 2,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Ambiguous
                ),
                CanonicalResolutionStopReason.Ambiguous
            },
            {
                new CanonicalIngredientSearchPage(
                    [],
                    query,
                    TotalRows: 0,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.NoMatch
                ),
                CanonicalResolutionStopReason.NoMatch
            },
            {
                new CanonicalIngredientSearchPage(
                    [],
                    query with
                    {
                        Offset = 1,
                    },
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.MissingCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate with { IsActive = false }],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InactiveCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [
                        magnumCandidate with
                        {
                            Ingredient = new IngredientIdentity("Hop", Guid.Empty),
                        },
                    ],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InvalidCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate with { Ingredient = new IngredientIdentity("Hop", null) }],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InvalidCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate with { Name = "   " }],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InvalidCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [
                        magnumCandidate with
                        {
                            Ingredient = new IngredientIdentity("InvalidKind", magnumCanonicalId),
                        },
                    ],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InvalidCandidate
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate],
                    query,
                    TotalRows: 2,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InconsistentUniquePage
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate],
                    query,
                    TotalRows: 1,
                    HasMore: true,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InconsistentUniquePage
            },
            {
                new CanonicalIngredientSearchPage(
                    [magnumCandidate, otherCandidate],
                    query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                ),
                CanonicalResolutionStopReason.InconsistentUniquePage
            },
        };
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"ingredients":[]}""")]
    [InlineData("""{"ingredients":[{"ingredientKind":"Hop"}]}""")]
    [InlineData(
        """{"ingredients":[{"canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002"}]}"""
    )]
    [InlineData(
        """{"ingredients":[{"ingredientKind":"Malt","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000001"}]}"""
    )]
    [InlineData(
        """{"ingredients":[{"canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000001"},{"canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000002"}]}"""
    )]
    public async Task HandleAsync_DetailedStockMismatchAfterSearch_RejectsBeforeInventoryDispatchWithTrace(
        string detailedArgsJson
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "d1",
                    InventoryToolNames.GetDetailed,
                    detailedArgsJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.BindingErrorCode);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedCanonicalBindingMismatch,
            result.ProposalTrace[1].Outcome
        );
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, result.ProposalTrace[1].Tool);
        Assert.Single(result.DispatchTrace);
    }

    [Theory]
    [InlineData(
        InventoryToolNames.CanonicalSearchIngredients,
        """{"text":"Pilsner"}""",
        InventoryTurnTraceTool.CanonicalSearchIngredients
    )]
    [InlineData(
        InventoryToolNames.ListPackageHistory,
        """{"packageId":"05df9845-6c03-4be8-ba7c-000000000001"}""",
        InventoryTurnTraceTool.InventoryListPackageHistory
    )]
    [InlineData(
        InventoryToolNames.RecordReceipt,
        """{"originalName":"Magnum","amount":100,"unit":"g","canonicalIngredientId":"05df9845-6c03-4be8-ba7c-000000000001"}""",
        InventoryTurnTraceTool.InventoryRecordReceipt
    )]
    public async Task HandleAsync_SearchFirstChain_RejectsSpoofedSecondSearchHistoryOrMutation(
        string spoofedToolName,
        string spoofedArgsJson,
        InventoryTurnTraceTool expectedTraceTool
    )
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: true);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "spoof-1",
                    spoofedToolName,
                    spoofedArgsJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(
                inventoryGroupEnabled: true,
                writesEnabled: true,
                mutationIdempotencyKey: "srv-key-spoof",
                canonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Single(harness.CanonicalQueries.SearchCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(expectedTraceTool, result.ProposalTrace[1].Tool);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedToolNotAvailable,
            result.ProposalTrace[1].Outcome
        );
    }

    [Fact]
    public async Task HandleAsync_CanonicalGroupDisabled_RejectsCanonicalSearchProposal()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(inventoryGroupEnabled: true, canonicalGroupEnabled: false)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
        var trace = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryTurnTraceTool.CanonicalSearchIngredients, trace.Tool);
        Assert.Equal(InventoryToolProposalOutcome.RejectedToolNotAvailable, trace.Outcome);
    }

    [Fact]
    public async Task HandleAsync_CanonicalOnlyTurn_DoesNotWidenToInventoryAfterUniqueSearch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "d1",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Что такое Magnum?"),
            CreateControls(inventoryGroupEnabled: false, canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Empty(harness.Model.RecordedCalls[1].Request.AvailableTools);
        Assert.Empty(harness.Queries.DetailedCalls);

        var stockSlashResult = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "/stock"),
            CreateControls(inventoryGroupEnabled: false, canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, stockSlashResult.Outcome);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task HandleAsync_TypedQueryErrorFromCanonicalSearch_PropagatesApplicationFailed()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var queryError = new QueryError(QueryFailureKind.InvalidRequest, "Text");
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(QueryResult<CanonicalIngredientSearchPage>.Failure(queryError));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, result.Outcome);
        Assert.Equal(queryError, result.QueryError);
        Assert.Single(harness.Model.RecordedCalls);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryTurnTraceTool.CanonicalSearchIngredients, dispatch.Tool);
        Assert.Equal(InventoryToolDispatchOutcome.ApplicationFailed, dispatch.Outcome);
    }

    [Fact]
    public async Task HandleAsync_ExceptionFromCanonicalSearch_PropagatesWithoutInterpretingAsNoMatch()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            throw new InvalidOperationException("Repository unavailable");

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(text: "Сколько у меня Magnum?"),
                CreateControls(canonicalGroupEnabled: true)
            )
        );
    }

    [Fact]
    public async Task HandleAsync_CancellationDuringCanonicalSearch_PropagatesOperationCanceledException()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        harness.CanonicalQueries.SearchHandler = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(magnumCanonicalId, "Hop", "Magnum")
                )
            );
        };

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(text: "Сколько у меня Magnum?"),
                CreateControls(canonicalGroupEnabled: true),
                cts.Token
            )
        );
    }

    [Fact]
    public async Task HandleAsync_BudgetExhaustedAfterCanonicalSearch_PreservesLastCanonicalSearchPage()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        var searchPage = CreateUniquePage(magnumCanonicalId, "Hop", "Magnum");
        harness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(QueryResult<CanonicalIngredientSearchPage>.Success(searchPage));

        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(30, 20, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько у меня Magnum?"),
            CreateControls(canonicalGroupEnabled: true, totalTokenBudget: 50)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Same(searchPage, result.CanonicalSearchPage);
        Assert.Single(harness.Model.RecordedCalls);
        Assert.Empty(harness.Queries.DetailedCalls);
    }

    [Fact]
    public async Task HandleAsync_UnauthorizedActor_RejectsBeforeCanonicalSearchOrModel()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(resolvedUserId: otherUserId, text: "Сколько у меня Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.PermissionDenied, result.Outcome);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.CanonicalQueries.SearchCalls);
    }

    [Fact]
    public async Task HandleAsync_ReusedHandler_ResetsCanonicalResolutionBetweenTurns()
    {
        var harness = CreateHarness(ownerUserId, canMutateDomain: false);
        harness.CanonicalQueries.SearchHandler = (query, _) =>
        {
            var id = query.Text == "Magnum" ? magnumCanonicalId : foreignCanonicalId;
            return Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    CreateUniquePage(id, "Hop", query.Text)
                )
            );
        };
        harness.Queries.DetailedHandler = (query, _) =>
        {
            var id = query.Ingredients![0].CanonicalIngredientId!.Value;
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(CreateDetailedPage(id, 100m, "g", "Hop"))
            );
        };

        // Turn 1: Magnum search -> Magnum detailed -> reply
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "t1-s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Magnum"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "t1-d1",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Turn 1 done",
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var turn1 = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Magnum?"),
            CreateControls(canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.TextReply, turn1.Outcome);

        // Turn 2: fresh discovery includes canonical search again and resolves different ID
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "t2-s1",
                    InventoryToolNames.CanonicalSearchIngredients,
                    """{"text":"Saaz"}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    "t2-d1",
                    InventoryToolNames.GetDetailed,
                    $$"""{"ingredients":[{"canonicalIngredientId":"{{foreignCanonicalId}}"}]}"""
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Turn 2 done",
                Usage: new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual)
            )
        );

        var turn2 = await harness.Handler.HandleAsync(
            CreateEnvelope(text: "Сколько Saaz?"),
            CreateControls(canonicalGroupEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.TextReply, turn2.Outcome);
        Assert.Contains(
            harness.Model.RecordedCalls[3].Request.AvailableTools,
            t => t.Name == InventoryToolNames.CanonicalSearchIngredients
        );
        Assert.Equal(
            foreignCanonicalId,
            harness.Queries.DetailedCalls[1].Query.Ingredients![0].CanonicalIngredientId
        );
    }

    private static CanonicalTurnTestHarness CreateHarness(Guid userId, bool canMutateDomain)
    {
        var actorContext = new StubActorContext(userId, canMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var binder = new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(
            queries,
            packageQueries,
            receiptCommands,
            actorContext
        );
        var model = new ScriptedInventoryTurnModel();
        var handler = new InventoryTextTurnHandler(
            actorContext,
            binder,
            adapter,
            canonicalQueries,
            model
        );
        return new CanonicalTurnTestHarness(
            handler,
            queries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model
        );
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        Guid? correlationId = null,
        Guid? resolvedUserId = null,
        bool isAllowed = true,
        bool isActive = true,
        InventoryTurnUpdateKind updateKind = InventoryTurnUpdateKind.TextMessage,
        string? text = "Сколько у меня Magnum?"
    ) =>
        new(
            CorrelationId: correlationId ?? Guid.NewGuid(),
            ResolvedUserId: resolvedUserId ?? ownerUserId,
            IsIdentityAllowed: isAllowed,
            IsIdentityActive: isActive,
            UpdateKind: updateKind,
            Text: text
        );

    private static InventoryTurnControls CreateControls(
        bool inventoryGroupEnabled = true,
        bool writesEnabled = false,
        string? mutationIdempotencyKey = null,
        int maxModelSteps = 5,
        int maxToolCalls = 5,
        int totalTokenBudget = 500,
        bool canonicalGroupEnabled = false
    ) =>
        new(
            InventoryGroupEnabled: inventoryGroupEnabled,
            WritesEnabled: writesEnabled,
            MutationIdempotencyKey: mutationIdempotencyKey,
            MaxModelSteps: maxModelSteps,
            MaxToolCalls: maxToolCalls,
            TotalTokenBudget: totalTokenBudget,
            CanonicalGroupEnabled: canonicalGroupEnabled
        );

    private static CanonicalIngredientSearchPage CreateUniquePage(
        Guid canonicalId,
        string? kind,
        string name
    ) =>
        new(
            Items:
            [
                new CanonicalIngredientCandidate(
                    Ingredient: new IngredientIdentity(kind, canonicalId),
                    Name: name,
                    ParentIngredient: null,
                    ParentName: null,
                    IsActive: true
                ),
            ],
            Query: new CanonicalIngredientSearchQuery(name),
            TotalRows: 1,
            HasMore: false,
            MatchStatus: CanonicalIngredientMatchStatus.Unique
        );

    private static InventoryDetailedPage CreateDetailedPage(
        Guid canonicalIngredientId,
        decimal amount,
        string unit,
        string name
    ) =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity(
                        CanonicalIngredientId: canonicalIngredientId
                    ),
                    InventoryItemId: null,
                    Name: name,
                    Unit: unit,
                    Amount: amount,
                    PackageCount: 1
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private sealed record CanonicalTurnTestHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model
    );
}
