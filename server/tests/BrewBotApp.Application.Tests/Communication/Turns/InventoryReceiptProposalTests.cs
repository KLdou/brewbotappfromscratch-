using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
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

public sealed class InventoryReceiptProposalTests
{
    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid otherUserId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"
    );
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"
    );
    private static readonly Guid packageId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
    private static readonly DateOnly usageDay = new(2026, 12, 31);
    private const string serverKey = "srv-proposal-key-001";
    private const string inventoryGroup = "inventory";

    private static readonly InventoryTurnConversationScope validScope = new(
        BotKey: "main-bot",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "thread-0"
    );

    [Fact]
    public void InventoryTurnOutcome_PreservesExistingNumericValuesAndAppendsReceiptProposed()
    {
        Assert.Equal(1, (int)InventoryTurnOutcome.TextReply);
        Assert.Equal(2, (int)InventoryTurnOutcome.StockDetailed);
        Assert.Equal(3, (int)InventoryTurnOutcome.ReceiptCommitted);
        Assert.Equal(4, (int)InventoryTurnOutcome.AuthenticationRequired);
        Assert.Equal(5, (int)InventoryTurnOutcome.PermissionDenied);
        Assert.Equal(6, (int)InventoryTurnOutcome.UnsupportedUpdateKind);
        Assert.Equal(7, (int)InventoryTurnOutcome.UnsupportedCommand);
        Assert.Equal(8, (int)InventoryTurnOutcome.InvalidRequest);
        Assert.Equal(9, (int)InventoryTurnOutcome.ProposalRejected);
        Assert.Equal(10, (int)InventoryTurnOutcome.ApplicationFailed);
        Assert.Equal(11, (int)InventoryTurnOutcome.ModelFailed);
        Assert.Equal(12, (int)InventoryTurnOutcome.TokenBudgetExhausted);
        Assert.Equal(13, (int)InventoryTurnOutcome.IterationLimitExceeded);
        Assert.Equal(14, (int)InventoryTurnOutcome.ClarificationRequired);
        Assert.Equal(15, (int)InventoryTurnOutcome.ReceiptProposed);
    }

    [Fact]
    public async Task ProposeAsync_ValidBoundReceipt_StopsBeforeDispatchAndReturnsExactArguments()
    {
        var events = new List<string>();
        var harness = CreateMeteredHarness(ownerUserId, canMutateDomain: true, events: events);
        var correlationId = Guid.NewGuid();
        var discoveryAttempt = Guid.NewGuid();
        var concreteAttempt = Guid.NewGuid();

        harness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(discoveryAttempt, 20, usageDay)
        );
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(concreteAttempt, 15, usageDay)
        );
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueStep(
            (_, _) =>
            {
                events.Add("model:discovery");
                return Task.FromResult(
                    new InventoryDomainDiscoveryResult(
                        SelectedDomain: inventoryGroup,
                        FinalText: null,
                        Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var argsJson =
            $$$"""{"originalName":"Pilsner Malt","amount":2.5,"unit":"kg","canonicalIngredientId":"{{{pilsnerCanonicalId}}}","ingredientKind":"Malt","purchasedOn":"2026-12-30"}""";
        harness.Model.EnqueueStep(
            (_, _) =>
            {
                events.Add("model:concrete");
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-prop-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: argsJson
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(4, 3, InventoryTokenUsageKind.Estimated)
                    )
                );
            }
        );

        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
        {
            events.Add("adapter:receipt");
            throw new InvalidOperationException(
                "ProposeAsync must never dispatch RecordReceiptAsync."
            );
        };

        var result = await harness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, correlationId, text: "Купил 2.5 кг Pilsner Malt"),
            CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: serverKey,
                totalTokenBudget: 40
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptProposed, result.Outcome);
        Assert.Equal(correlationId, result.CorrelationId);
        Assert.Equal(
            new InventoryReceiptArguments(
                OriginalName: "Pilsner Malt",
                Amount: 2.5m,
                Unit: "kg",
                CanonicalIngredientId: pilsnerCanonicalId,
                IngredientKind: "Malt",
                PurchasedOn: new DateOnly(2026, 12, 30)
            ),
            result.ProposedReceipt
        );
        Assert.Null(result.CommittedReceipt);
        Assert.Null(result.ReplyText);
        Assert.Null(result.QueryError);
        Assert.Null(result.CommandError);
        Assert.Null(result.BindingErrorCode);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(5L, result.TokenUsage.ActualTokens);
        Assert.Equal(7L, result.TokenUsage.EstimatedTokens);

        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(correlationId, proposal.CorrelationId);
        Assert.Equal(1, proposal.Ordinal);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, proposal.Tool);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, proposal.Outcome);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);

        Assert.Equal(
            ["reserve", "model:discovery", "settle", "reserve", "model:concrete", "settle"],
            events
        );
    }

    [Fact]
    public async Task ProposeAsync_AfterReadDispatch_KeepsPriorReadDispatchAndStopsBeforeReceipt()
    {
        var harness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: true);
        var detailedPage = CreateDetailedPage(pilsnerCanonicalId, 1.5m, "kg");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "read-1",
                            ToolName: InventoryToolNames.GetDetailed,
                            ArgumentsJson: "{}"
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );
        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-2",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: """{"originalName":"Pilsner","amount":3,"unit":"kg"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var correlationId = Guid.NewGuid();
        var result = await harness.Handler.ProposeAsync(
            CreateEnvelope(
                ownerUserId,
                correlationId,
                text: "Проверь остаток и добавь 3 кг Pilsner"
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptProposed, result.Outcome);
        Assert.Same(detailedPage, result.DetailedPage);
        Assert.Equal(new InventoryReceiptArguments("Pilsner", 3m, "kg"), result.ProposedReceipt);
        Assert.Null(result.CommittedReceipt);
        Assert.Null(result.ReplyText);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(2, result.ProposalTrace.Count);
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, result.ProposalTrace[0].Tool);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, result.ProposalTrace[0].Outcome);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, result.ProposalTrace[1].Tool);
        Assert.Equal(InventoryToolProposalOutcome.Accepted, result.ProposalTrace[1].Outcome);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryGetDetailed, dispatch.Tool);
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, dispatch.Outcome);
        Assert.Single(harness.Queries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ProposeAsync_ReadOnlyOrMissingServerKey_DeniesReceiptProposal()
    {
        var readOnlyCases = new (
            bool CanMutate,
            bool GroupEnabled,
            bool WritesEnabled,
            string? Key
        )[]
        {
            (false, true, true, serverKey),
            (true, false, true, serverKey),
            (true, true, false, serverKey),
            (true, true, true, null),
            (true, true, true, "   "),
            (true, true, true, "bad\0key"),
            (true, true, true, new string('k', 257)),
        };

        foreach (var testCase in readOnlyCases)
        {
            var harness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: testCase.CanMutate);
            harness.Model.EnqueueStep(
                (_, _) =>
                    Task.FromResult(
                        new InventoryTurnModelStepResult(
                            Proposal: new InventoryToolCallProposal(
                                CallId: "rcpt-denied",
                                ToolName: InventoryToolNames.RecordReceipt,
                                ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                            ),
                            FinalText: null,
                            Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                        )
                    )
            );

            var result = await harness.Handler.ProposeAsync(
                CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 1 кг Pilsner"),
                CreateControls(
                    inventoryGroupEnabled: testCase.GroupEnabled,
                    writesEnabled: testCase.WritesEnabled,
                    mutationIdempotencyKey: testCase.Key
                )
            );

            Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
            Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
            Assert.Null(result.ProposedReceipt);
            Assert.Null(result.CommittedReceipt);
            Assert.Equal(0, result.ToolCallsDispatched);
            Assert.Empty(result.DispatchTrace);
            Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        }
    }

    [Fact]
    public async Task ProposeAsync_AuthContextAndCancellationGuards_Preserved()
    {
        var emptyActor = CreateUnmeteredHarness(Guid.Empty, canMutateDomain: false);
        var authResult = await emptyActor.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 1 кг"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );
        Assert.Equal(InventoryTurnOutcome.AuthenticationRequired, authResult.Outcome);
        Assert.Null(authResult.ProposedReceipt);

        var harness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: true);
        var wrongOwner = await harness.Handler.ProposeAsync(
            CreateEnvelope(otherUserId, Guid.NewGuid(), text: "Купил 1 кг"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, wrongOwner.Outcome);
        Assert.Null(wrongOwner.ProposedReceipt);

        var wrongContextOwner = await harness.Handler.ProposeAsync(
            CreateEnvelope(
                ownerUserId,
                Guid.NewGuid(),
                text: "Купил 1 кг",
                scope: validScope,
                trustedContext: new InventoryTrustedTurnContext(
                    otherUserId,
                    validScope,
                    new PendingReceiptClarificationTurnSelection(
                        new InventoryKnownIngredient(pilsnerCanonicalId, "Malt", "Pilsner")
                    )
                )
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, wrongContextOwner.Outcome);
        Assert.Null(wrongContextOwner.ProposedReceipt);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.Handler.ProposeAsync(
                CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 1 кг"),
                CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey),
                cts.Token
            )
        );
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ProposeAsync_BudgetOverspent_RejectsReceiptProposalAndSettlesFullUsage()
    {
        var harness = CreateMeteredHarness(ownerUserId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-overspent",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(4, 3, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var result = await harness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 1 кг Pilsner"),
            CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: serverKey,
                totalTokenBudget: 30
            )
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Null(result.ProposedReceipt);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(0, result.ToolCallsDispatched);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedBudgetExceeded, proposal.Outcome);
        Assert.Equal(2, harness.Meter.SettleCalls.Count);
        Assert.Equal(7L, harness.Meter.SettleCalls[1].ChargedTokens);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ProposeAsync_WrongCanonicalOrContextMismatch_RejectsProposal()
    {
        var contextHarness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: true);
        contextHarness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-wrong-canon",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$$"""{"originalName":"Magnum","amount":0.1,"unit":"kg","canonicalIngredientId":"{{{magnumCanonicalId}}}","ingredientKind":"Hop"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var mismatch = await contextHarness.Handler.ProposeAsync(
            CreateEnvelope(
                ownerUserId,
                Guid.NewGuid(),
                text: "Купил 100 г",
                scope: validScope,
                trustedContext: new InventoryTrustedTurnContext(
                    ownerUserId,
                    validScope,
                    new PendingReceiptClarificationTurnSelection(
                        new InventoryKnownIngredient(pilsnerCanonicalId, "Malt", "Pilsner")
                    )
                )
            ),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, mismatch.Outcome);
        Assert.Null(mismatch.ProposedReceipt);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedContextConstraintMismatch,
            Assert.Single(mismatch.ProposalTrace).Outcome
        );
        Assert.Empty(contextHarness.ReceiptCommands.ReceiptCalls);

        // After canonical_search_ingredients resolves a unique candidate, mutations are disabled.
        var canonicalHarness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: true);
        canonicalHarness.CanonicalQueries.SearchHandler = (_, _) =>
            Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    new CanonicalIngredientSearchPage(
                        MatchStatus: CanonicalIngredientMatchStatus.Unique,
                        Items:
                        [
                            new CanonicalIngredientCandidate(
                                Ingredient: new IngredientIdentity(
                                    IngredientKind: "Malt",
                                    CanonicalIngredientId: pilsnerCanonicalId
                                ),
                                Name: "Pilsner Malt",
                                ParentIngredient: null,
                                ParentName: null,
                                IsActive: true
                            ),
                        ],
                        Query: new BrewBotApp.Application.Canonical.Models.Queries.CanonicalIngredientSearchQuery(
                            "Pilsner"
                        ),
                        TotalRows: 1,
                        HasMore: false
                    )
                )
            );
        canonicalHarness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "canon-1",
                            ToolName: InventoryToolNames.CanonicalSearchIngredients,
                            ArgumentsJson: """{"text":"Pilsner"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );
        canonicalHarness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-after-canon",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$$"""{"originalName":"Pilsner","amount":1,"unit":"kg","canonicalIngredientId":"{{{pilsnerCanonicalId}}}","ingredientKind":"Malt"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var afterCanon = await canonicalHarness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 1 кг Pilsner"),
            CreateControls(
                writesEnabled: true,
                canonicalGroupEnabled: true,
                mutationIdempotencyKey: serverKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, afterCanon.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, afterCanon.BindingErrorCode);
        Assert.Null(afterCanon.ProposedReceipt);
        Assert.Equal(1, afterCanon.ToolCallsDispatched);
        Assert.Empty(canonicalHarness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ProposeAsync_OrdinaryReadsTextAndSlashStock_BehaveUnchanged()
    {
        var harness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: false);
        var detailedPage = CreateDetailedPage(pilsnerCanonicalId, 4m, "kg");
        harness.Queries.DetailedHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryDetailedPage>.Success(detailedPage));

        var stockResult = await harness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "/stock"),
            CreateControls(writesEnabled: false)
        );
        Assert.Equal(InventoryTurnOutcome.StockDetailed, stockResult.Outcome);
        Assert.Same(detailedPage, stockResult.DetailedPage);
        Assert.Null(stockResult.ProposedReceipt);
        Assert.Equal(1, stockResult.ToolCallsDispatched);

        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "На складе 4 кг Pilsner.",
                        Usage: new InventoryTokenUsage(3, 4, InventoryTokenUsageKind.Actual)
                    )
                )
        );
        var textResult = await harness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Сколько у меня солода?"),
            CreateControls(writesEnabled: false)
        );
        Assert.Equal(InventoryTurnOutcome.TextReply, textResult.Outcome);
        Assert.Equal("На складе 4 кг Pilsner.", textResult.ReplyText);
        Assert.Null(textResult.ProposedReceipt);

        var historyPage = new InventoryPackageHistoryPage(
            PackageId: packageId,
            Unit: "kg",
            Items: [],
            Query: new InventoryPackageHistoryQuery(packageId),
            TotalRows: 0,
            HasMore: false
        );
        harness.PackageQueries.HistoryHandler = (_, _) =>
            Task.FromResult(QueryResult<InventoryPackageHistoryPage>.Success(historyPage));
        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "hist-1",
                            ToolName: InventoryToolNames.ListPackageHistory,
                            ArgumentsJson: $$$"""{"packageId":"{{{packageId}}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );
        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "История пуста.",
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var historyResult = await harness.Handler.ProposeAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Покажи историю пакета"),
            CreateControls(writesEnabled: false)
        );
        Assert.Equal(InventoryTurnOutcome.TextReply, historyResult.Outcome);
        Assert.Same(historyPage, historyResult.PackageHistoryPage);
        Assert.Null(historyResult.ProposedReceipt);
        Assert.Equal(1, historyResult.ToolCallsDispatched);
    }

    [Fact]
    public async Task HandleAsync_OldCommitPath_RemainsUnchanged()
    {
        var harness = CreateUnmeteredHarness(ownerUserId, canMutateDomain: true);
        var committed = new RecordInventoryReceiptResult(
            OperationId: Guid.NewGuid(),
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: 5m,
            Unit: "kg",
            CommittedAt: new DateTimeOffset(2026, 12, 31, 8, 0, 0, TimeSpan.Zero),
            WasReplayed: false
        );
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(committed));
        harness.Model.EnqueueStep(
            (_, _) =>
                Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-commit-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: """{"originalName":"Pilsner","amount":5,"unit":"kg"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerUserId, Guid.NewGuid(), text: "Купил 5 кг Pilsner"),
            CreateControls(writesEnabled: true, mutationIdempotencyKey: serverKey)
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Same(committed, result.CommittedReceipt);
        Assert.Null(result.ProposedReceipt);
        Assert.Equal(1, result.ToolCallsDispatched);
        var dispatch = Assert.Single(result.DispatchTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, dispatch.Tool);
        Assert.Equal(InventoryToolDispatchOutcome.Succeeded, dispatch.Outcome);
        Assert.Single(harness.ReceiptCommands.ReceiptCalls);
    }

    private static UnmeteredHarness CreateUnmeteredHarness(Guid userId, bool canMutateDomain)
    {
        var actor = new StubActorContext(userId, canMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();
        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);
        var handler = new InventoryTextTurnHandler(
            actor,
            new InventoryToolBinder(),
            adapter,
            canonicalQueries,
            model
        );
        return new UnmeteredHarness(
            handler,
            queries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model
        );
    }

    private static MeteredHarness CreateMeteredHarness(
        Guid userId,
        bool canMutateDomain,
        List<string>? events = null
    )
    {
        var actor = new StubActorContext(userId, canMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();
        var discovery = new ScriptedDomainDiscoveryModel();
        var meter = new ScriptedTokenMeter(events);
        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);
        var handler = new InventoryTextTurnHandler(
            actor,
            new InventoryToolBinder(),
            adapter,
            canonicalQueries,
            model,
            discovery,
            meter
        );
        return new MeteredHarness(
            handler,
            queries,
            packageQueries,
            receiptCommands,
            canonicalQueries,
            model,
            discovery,
            meter
        );
    }

    private static InventoryVerifiedTurnEnvelope CreateEnvelope(
        Guid resolvedUserId,
        Guid correlationId,
        string text,
        InventoryTurnConversationScope? scope = null,
        InventoryTrustedTurnContext? trustedContext = null
    ) =>
        new(
            CorrelationId: correlationId,
            ResolvedUserId: resolvedUserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: text,
            ConversationScope: scope,
            TrustedContext: trustedContext
        );

    private static InventoryTurnControls CreateControls(
        bool inventoryGroupEnabled = true,
        bool writesEnabled = false,
        bool canonicalGroupEnabled = false,
        string? mutationIdempotencyKey = null,
        int maxModelSteps = 5,
        int maxToolCalls = 5,
        int totalTokenBudget = 500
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

    private static InventoryDetailedPage CreateDetailedPage(
        Guid canonicalIngredientId,
        decimal amount,
        string unit
    ) =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity(
                        CanonicalIngredientId: canonicalIngredientId
                    ),
                    InventoryItemId: null,
                    Name: "Pilsner",
                    Unit: unit,
                    Amount: amount,
                    PackageCount: 1
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private sealed class ScriptedTokenMeter : IInventoryTokenMeter
    {
        private readonly List<string>? events;
        private readonly Queue<InventoryTokenAdmission> reserveQueue = new();
        private readonly Queue<InventoryTokenSettlementStatus> settleQueue = new();
        private readonly List<(
            Guid OwnerUserId,
            InventoryTokenAdmission Admission,
            long ChargedTokens
        )> settleCalls = [];

        public ScriptedTokenMeter(List<string>? events = null)
        {
            this.events = events;
        }

        public IReadOnlyList<(
            Guid OwnerUserId,
            InventoryTokenAdmission Admission,
            long ChargedTokens
        )> SettleCalls => this.settleCalls;

        public void EnqueueReserve(InventoryTokenAdmission admission) =>
            this.reserveQueue.Enqueue(admission);

        public void EnqueueSettle(InventoryTokenSettlementStatus status) =>
            this.settleQueue.Enqueue(status);

        public Task<InventoryTokenAdmission> ReserveAsync(
            Guid ownerUserId,
            Guid correlationId,
            int requestedTokens,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.events?.Add("reserve");
            return Task.FromResult(this.reserveQueue.Dequeue());
        }

        public Task<InventoryTokenSettlementStatus> SettleAsync(
            Guid ownerUserId,
            InventoryTokenAdmission admission,
            long chargedTokens,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.events?.Add("settle");
            this.settleCalls.Add((ownerUserId, admission, chargedTokens));
            return Task.FromResult(this.settleQueue.Dequeue());
        }
    }

    private sealed class ScriptedDomainDiscoveryModel : IInventoryDomainDiscoveryModel
    {
        private readonly Queue<
            Func<
                InventoryDomainDiscoveryRequest,
                CancellationToken,
                Task<InventoryDomainDiscoveryResult>
            >
        > steps = new();

        public void EnqueueResult(InventoryDomainDiscoveryResult result) =>
            this.steps.Enqueue((_, _) => Task.FromResult(result));

        public void EnqueueStep(
            Func<
                InventoryDomainDiscoveryRequest,
                CancellationToken,
                Task<InventoryDomainDiscoveryResult>
            > step
        ) => this.steps.Enqueue(step);

        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        ) => this.steps.Dequeue()(request, cancellationToken);
    }

    private sealed record UnmeteredHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model
    );

    private sealed record MeteredHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model,
        ScriptedDomainDiscoveryModel Discovery,
        ScriptedTokenMeter Meter
    );
}
