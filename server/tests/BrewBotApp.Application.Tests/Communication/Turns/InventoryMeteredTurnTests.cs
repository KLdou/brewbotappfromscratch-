using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Turns;

public sealed class InventoryMeteredTurnTests
{
    private static readonly Guid ownerOneId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ownerTwoId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateOnly usageDay = new(2026, 12, 31);
    private const string inventoryGroup = "inventory";
    private const string serverIdempotencyKey = "srv-metered-idemp-key-01";

    private static readonly InventoryTurnConversationScope validScope = new(
        BotKey: "main-bot",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "thread-0"
    );

    private const string validReceiptJson = """{"originalName":"Pilsner","amount":1,"unit":"kg"}""";

    [Fact]
    public void Constructor_NullDiscoveryOrMeter_ThrowsArgumentNullException()
    {
        var actor = new StubActorContext(ownerOneId, canMutateDomain: true);
        var binder = new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(
            new RecordingInventoryQueries(),
            new RecordingInventoryPackageQueries(),
            new RecordingInventoryReceiptCommands(),
            actor
        );
        var canonical = new RecordingCanonicalIngredientQueries();
        var model = new ScriptedInventoryTurnModel();
        var discovery = new ScriptedInventoryDomainDiscoveryModel();
        var meter = new ScriptedInventoryTokenMeter();

        Assert.Throws<ArgumentNullException>(() =>
            new InventoryTextTurnHandler(actor, binder, adapter, canonical, model, null!, meter)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryTextTurnHandler(actor, binder, adapter, canonical, model, discovery, null!)
        );
    }

    [Fact]
    public void AdmissionFactories_EnforceInvariants()
    {
        var attemptId = Guid.NewGuid();
        var granted = InventoryTokenAdmission.Granted(attemptId, 5, usageDay);
        Assert.True(granted.IsGranted);
        Assert.Equal(InventoryTokenAdmissionStatus.Granted, granted.Status);
        Assert.Equal(attemptId, granted.AttemptId);
        Assert.Equal(5, granted.GrantedTokens);
        Assert.Equal(usageDay, granted.UsageDay);

        Assert.Throws<ArgumentException>(() =>
            InventoryTokenAdmission.Granted(Guid.Empty, 5, usageDay)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryTokenAdmission.Granted(attemptId, 0, usageDay)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryTokenAdmission.Granted(attemptId, -1, usageDay)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryTokenAdmission.Granted(attemptId, 5, default)
        );

        var exhausted = InventoryTokenAdmission.DeniedExhausted();
        Assert.False(exhausted.IsGranted);
        Assert.Equal(InventoryTokenAdmissionStatus.DeniedExhausted, exhausted.Status);
        Assert.Equal(Guid.Empty, exhausted.AttemptId);
        Assert.Equal(0, exhausted.GrantedTokens);
        Assert.Null(exhausted.UsageDay);

        var failed = InventoryTokenAdmission.Failed();
        Assert.False(failed.IsGranted);
        Assert.Equal(InventoryTokenAdmissionStatus.Failed, failed.Status);
    }

    [Fact]
    public async Task HappyPath_BothStages_ReservesAndSettlesInOrder_WithTrustedIdentity()
    {
        var events = new List<string>();
        var harness = CreateHarness(ownerOneId, canMutateDomain: true, events: events);
        var correlationId = Guid.NewGuid();
        var discoveryAttempt = Guid.NewGuid();
        var concreteAttempt = Guid.NewGuid();

        harness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(discoveryAttempt, 10, usageDay)
        );
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(concreteAttempt, 12, usageDay)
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
                        Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );
        harness.Model.EnqueueStep(
            (_, _) =>
            {
                events.Add("model:concrete");
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "rcpt-1",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: validReceiptJson
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Estimated)
                    )
                );
            }
        );

        var expectedReceipt = CreateReceiptResult();
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
        {
            events.Add("adapter:receipt");
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Success(expectedReceipt)
            );
        };

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId, correlationId),
            CreateControls(totalTokenBudget: 20, writesEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Equal(expectedReceipt, result.CommittedReceipt);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(3L, result.TokenUsage.ActualTokens);
        Assert.Equal(6L, result.TokenUsage.EstimatedTokens);

        Assert.Equal(
            [
                "reserve",
                "model:discovery",
                "settle",
                "reserve",
                "model:concrete",
                "settle",
                "adapter:receipt",
            ],
            events
        );

        Assert.Equal(2, harness.Meter.ReserveCalls.Count);
        Assert.Equal((ownerOneId, correlationId, 20), harness.Meter.ReserveCalls[0]);
        Assert.Equal((ownerOneId, correlationId, 17), harness.Meter.ReserveCalls[1]);

        Assert.Equal(2, harness.Meter.SettleCalls.Count);
        Assert.Equal(ownerOneId, harness.Meter.SettleCalls[0].OwnerUserId);
        Assert.Equal(discoveryAttempt, harness.Meter.SettleCalls[0].Admission.AttemptId);
        Assert.Equal(3L, harness.Meter.SettleCalls[0].ChargedTokens);
        Assert.Equal(ownerOneId, harness.Meter.SettleCalls[1].OwnerUserId);
        Assert.Equal(concreteAttempt, harness.Meter.SettleCalls[1].Admission.AttemptId);
        Assert.Equal(6L, harness.Meter.SettleCalls[1].ChargedTokens);

        Assert.Equal(10, harness.Discovery.RecordedCalls[0].Request.RemainingTokenBudget);
        Assert.Equal(12, harness.Model.RecordedCalls[0].Request.RemainingTokenBudget);
    }

    [Fact]
    public async Task Exhausted_BeforeDiscovery_ReturnsTokenBudgetExhausted_WithoutModelStepOrRetry()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.DeniedExhausted());

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(InventoryTurnTokenTotals.Zero, result.TokenUsage);
        Assert.Single(harness.Meter.ReserveCalls);
        Assert.Empty(harness.Meter.SettleCalls);
        Assert.Empty(harness.Discovery.RecordedCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task Exhausted_BeforeConcreteStep_SettlesDiscovery_ReturnsTokenBudgetExhausted()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.DeniedExhausted());
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(3L, result.TokenUsage.ActualTokens);
        Assert.Equal(2, harness.Meter.ReserveCalls.Count);
        Assert.Single(harness.Meter.SettleCalls);
        Assert.Equal(3L, harness.Meter.SettleCalls[0].ChargedTokens);
        Assert.Single(harness.Discovery.RecordedCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task CappedGrant_ConcreteUsageExceedsGrant_RejectsValidReceiptAndSettlesFullUsage()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-over",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, writesEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(6L, result.TokenUsage.ActualTokens);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(5, harness.Model.RecordedCalls[0].Request.RemainingTokenBudget);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryTurnTraceTool.InventoryRecordReceipt, proposal.Tool);
        Assert.Equal(InventoryToolProposalOutcome.RejectedBudgetExceeded, proposal.Outcome);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
        Assert.Equal(2, harness.Meter.SettleCalls.Count);
        Assert.Equal(6L, harness.Meter.SettleCalls[1].ChargedTokens);
    }

    [Fact]
    public async Task CappedGrant_DiscoveryUsageExceedsGrant_SettlesFullUsageAndSkipsConcrete()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(4, 2, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(6L, result.TokenUsage.EstimatedTokens);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(5, harness.Discovery.RecordedCalls[0].Request.RemainingTokenBudget);
        Assert.Single(harness.Meter.SettleCalls);
        Assert.Equal(6L, harness.Meter.SettleCalls[0].ChargedTokens);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task CappedGrant_ConcreteFinalTextExceedsGrant_SettlesFullUsageAndSuppressesReply()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Must not leak overbudget text",
                Usage: new InventoryTokenUsage(3, 3, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Equal(7L, result.TokenUsage.ActualTokens);
        Assert.Equal(6L, harness.Meter.SettleCalls[1].ChargedTokens);
    }

    [Fact]
    public async Task MixedActualAndEstimatedUsage_TracksAndSettlesEachStep()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Queries.DetailedHandler = (query, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(Items: [], Query: query, TotalRows: 0, HasMore: false)
                )
            );

        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 17, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 13, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Estimated)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "read-1",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Done.",
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, maxModelSteps: 3)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Done.", result.ReplyText);
        Assert.Equal(4L, result.TokenUsage.ActualTokens);
        Assert.Equal(5L, result.TokenUsage.EstimatedTokens);
        Assert.Equal(9L, result.TokenUsage.TotalTokens);
        Assert.Equal([20, 17, 13], harness.Meter.ReserveCalls.Select(c => c.RequestedTokens));
        Assert.Equal([3L, 4L, 2L], harness.Meter.SettleCalls.Select(c => c.ChargedTokens));
    }

    [Fact]
    public async Task HugeUsage_SettlesFullLongTotal_WithoutIntOverflow()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "huge",
                Usage: new InventoryTokenUsage(
                    int.MaxValue,
                    int.MaxValue,
                    InventoryTokenUsageKind.Actual
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        var expectedTotal = (long)int.MaxValue + int.MaxValue;
        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Equal(expectedTotal, result.TokenUsage.ActualTokens);
        Assert.Equal(expectedTotal, Assert.Single(harness.Meter.SettleCalls).ChargedTokens);
    }

    [Fact]
    public async Task MalformedDiscovery_BothSelectionAndFinalText_SettlesBeforeModelFailed()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: "conflicting",
                Usage: new InventoryTokenUsage(2, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Equal(4L, result.TokenUsage.ActualTokens);
        Assert.Equal(4L, Assert.Single(harness.Meter.SettleCalls).ChargedTokens);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task MalformedDiscovery_UnofferedDomain_SettlesBeforeModelFailed()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: "recipes",
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 1, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(4L, result.TokenUsage.EstimatedTokens);
        Assert.Equal(4L, Assert.Single(harness.Meter.SettleCalls).ChargedTokens);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task MalformedConcrete_BothProposalAndFinalText_SettlesBeforeModelFailedAndTraces()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 18, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "bad-1",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: "Also text",
                Usage: new InventoryTokenUsage(2, 3, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, writesEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Equal(7L, result.TokenUsage.ActualTokens);
        var proposal = Assert.Single(result.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedMalformedProposal, proposal.Outcome);
        Assert.Equal(5L, harness.Meter.SettleCalls[1].ChargedTokens);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task ExactLastToken_TextReply_Succeeds()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 3, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Exact fit.",
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 5)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Exact fit.", result.ReplyText);
        Assert.Equal(5L, result.TokenUsage.ActualTokens);
        Assert.Equal([2L, 3L], harness.Meter.SettleCalls.Select(c => c.ChargedTokens));
    }

    [Fact]
    public async Task ExactLastToken_ValidReceiptProposal_SettlesAndCommits()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        var expectedReceipt = CreateReceiptResult();
        harness.ReceiptCommands.ReceiptHandler = (_, _) =>
            Task.FromResult(CommandResult<RecordInventoryReceiptResult>.Success(expectedReceipt));

        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 3, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-exact",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 5, writesEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Equal(expectedReceipt, result.CommittedReceipt);
        Assert.Equal(5L, result.TokenUsage.ActualTokens);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal([2L, 3L], harness.Meter.SettleCalls.Select(c => c.ChargedTokens));
    }

    [Fact]
    public async Task ExactLastToken_ReadToolCall_StopsBeforeNextReserve()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Queries.DetailedHandler = (query, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(Items: [], Query: query, TotalRows: 0, HasMore: false)
                )
            );

        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 5, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 3, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "read-exact",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 5, maxModelSteps: 3)
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, result.Outcome);
        Assert.Equal(2, harness.Meter.ReserveCalls.Count);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
    }

    public static TheoryData<string, InventoryTokenAdmission?> InvalidAdmissions =>
        new()
        {
            { "failed", InventoryTokenAdmission.Failed() },
            { "null", null },
            {
                "empty-attempt",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.Granted,
                    Guid.Empty,
                    5,
                    usageDay
                )
            },
            {
                "zero-grant",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.Granted,
                    Guid.NewGuid(),
                    0,
                    usageDay
                )
            },
            {
                "negative-grant",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.Granted,
                    Guid.NewGuid(),
                    -2,
                    usageDay
                )
            },
            {
                "grant-exceeds-requested",
                InventoryTokenAdmission.Granted(Guid.NewGuid(), 21, usageDay)
            },
            {
                "missing-day",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.Granted,
                    Guid.NewGuid(),
                    5,
                    null
                )
            },
            {
                "default-day",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.Granted,
                    Guid.NewGuid(),
                    5,
                    default(DateOnly)
                )
            },
            {
                "corrupted-exhausted-attempt",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.DeniedExhausted,
                    Guid.NewGuid(),
                    0,
                    null
                )
            },
            {
                "corrupted-exhausted-units",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.DeniedExhausted,
                    Guid.Empty,
                    3,
                    null
                )
            },
            {
                "corrupted-exhausted-day",
                new InventoryTokenAdmission(
                    InventoryTokenAdmissionStatus.DeniedExhausted,
                    Guid.Empty,
                    0,
                    usageDay
                )
            },
            {
                "unknown-status",
                new InventoryTokenAdmission(
                    (InventoryTokenAdmissionStatus)99,
                    Guid.NewGuid(),
                    5,
                    usageDay
                )
            },
        };

    [Theory]
    [MemberData(nameof(InvalidAdmissions))]
    public async Task InvalidAdmission_OnDiscovery_ReturnsModelFailed_WithoutStepOrModel(
        string caseName,
        InventoryTokenAdmission? admission
    )
    {
        _ = caseName;
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(admission!);

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Empty(harness.Discovery.RecordedCalls);
        Assert.Empty(harness.Model.RecordedCalls);
        Assert.Empty(harness.Meter.SettleCalls);
    }

    [Fact]
    public async Task ReserveThrowsException_ReturnsModelFailed_WithoutStepOrModel()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserveStep(
            (_, _, _, _) => throw new InvalidOperationException("store unavailable")
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(0, result.ModelStepsExecuted);
        Assert.Empty(harness.Discovery.RecordedCalls);
        Assert.Empty(harness.Meter.SettleCalls);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("unknown")]
    [InlineData("throws")]
    public async Task FailedSettlement_OnConcreteReceipt_ReturnsModelFailed_RecordsUsage_SuppressesDispatch(
        string settlementMode
    )
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        if (settlementMode == "throws")
        {
            harness.Meter.EnqueueSettleStep(
                (_, _, _, _) => throw new InvalidOperationException("settle failed")
            );
        }
        else
        {
            var status =
                settlementMode == "failed"
                    ? InventoryTokenSettlementStatus.Failed
                    : (InventoryTokenSettlementStatus)99;
            harness.Meter.EnqueueSettle(status);
        }

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-unsettled",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Estimated)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, writesEnabled: true)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(2L, result.TokenUsage.ActualTokens);
        Assert.Equal(5L, result.TokenUsage.EstimatedTokens);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Empty(result.ProposalTrace);
        Assert.Empty(result.DispatchTrace);
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task FailedSettlement_OnDiscoveryFinalText_ReturnsModelFailed_RecordsUsage_SuppressesReply()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Failed);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Should not be returned",
                Usage: new InventoryTokenUsage(2, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Null(result.ReplyText);
        Assert.Equal(4L, result.TokenUsage.ActualTokens);
    }

    [Fact]
    public async Task ModelFailure_AndInvalidUsage_LeaveReservationOutstanding()
    {
        var harnessThrows = CreateHarness(ownerOneId, canMutateDomain: true);
        harnessThrows.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
        );
        harnessThrows.Discovery.EnqueueStep((_, _) => throw new InvalidOperationException("boom"));

        var throwsResult = await harnessThrows.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.ModelFailed, throwsResult.Outcome);
        Assert.Empty(harnessThrows.Meter.SettleCalls);

        var harnessNull = CreateHarness(ownerOneId, canMutateDomain: true);
        harnessNull.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
        );
        harnessNull.Discovery.EnqueueResult(null!);

        var nullResult = await harnessNull.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.ModelFailed, nullResult.Outcome);
        Assert.Empty(harnessNull.Meter.SettleCalls);

        var harnessBadUsage = CreateHarness(ownerOneId, canMutateDomain: true);
        harnessBadUsage.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay)
        );
        harnessBadUsage.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harnessBadUsage.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 15, usageDay)
        );
        harnessBadUsage.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harnessBadUsage.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "bad-usage",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(-1, 2, InventoryTokenUsageKind.Actual)
            )
        );

        var badUsageResult = await harnessBadUsage.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, writesEnabled: true)
        );
        Assert.Equal(InventoryTurnOutcome.ModelFailed, badUsageResult.Outcome);
        Assert.Single(harnessBadUsage.Meter.SettleCalls);
        var proposal = Assert.Single(badUsageResult.ProposalTrace);
        Assert.Equal(InventoryToolProposalOutcome.RejectedInvalidUsage, proposal.Outcome);
        Assert.Empty(harnessBadUsage.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task Cancellation_DuringAndAfterReserve_PropagatesWithoutModelOrSettle()
    {
        using var preCts = new CancellationTokenSource();
        preCts.Cancel();
        var preHarness = CreateHarness(ownerOneId, canMutateDomain: true);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            preHarness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20),
                preCts.Token
            )
        );
        Assert.Empty(preHarness.Meter.ReserveCalls);

        var duringHarness = CreateHarness(ownerOneId, canMutateDomain: true);
        duringHarness.Meter.EnqueueReserveStep(
            (_, _, _, _) => throw new OperationCanceledException()
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            duringHarness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20)
            )
        );
        Assert.Empty(duringHarness.Discovery.RecordedCalls);
        Assert.Empty(duringHarness.Meter.SettleCalls);

        using var lateCts = new CancellationTokenSource();
        var lateHarness = CreateHarness(ownerOneId, canMutateDomain: true);
        lateHarness.Meter.EnqueueReserveStep(
            (_, _, _, _) =>
            {
                lateCts.Cancel();
                return Task.FromResult(
                    InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
                );
            }
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            lateHarness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20),
                lateCts.Token
            )
        );
        Assert.Empty(lateHarness.Discovery.RecordedCalls);
        Assert.Empty(lateHarness.Meter.SettleCalls);
    }

    [Fact]
    public async Task Cancellation_DuringAndAfterModel_PropagatesWithoutSettle()
    {
        using var lateCts = new CancellationTokenSource();
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Discovery.EnqueueStep(
            (_, _) =>
            {
                lateCts.Cancel();
                return Task.FromResult(
                    new InventoryDomainDiscoveryResult(
                        SelectedDomain: null,
                        FinalText: "cancelled",
                        Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20),
                lateCts.Token
            )
        );
        Assert.Empty(harness.Meter.SettleCalls);
    }

    [Fact]
    public async Task Cancellation_DuringAndAfterSettle_PropagatesWithoutDispatchingReceipt()
    {
        using var lateCts = new CancellationTokenSource();
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettleStep(
            (_, _, _, _) =>
            {
                lateCts.Cancel();
                return Task.FromResult(InventoryTokenSettlementStatus.Settled);
            }
        );

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-late-cancel",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20, writesEnabled: true),
                lateCts.Token
            )
        );
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    [Fact]
    public async Task PrechecksAndSlashBypass_DoZeroMetering()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Queries.DetailedHandler = (query, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(Items: [], Query: query, TotalRows: 0, HasMore: false)
                )
            );

        var slashResult = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId, text: "/stock"),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.StockDetailed, slashResult.Outcome);

        var deniedResult = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerTwoId),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, deniedResult.Outcome);

        var invalidResult = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId, correlationId: Guid.Empty),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.InvalidRequest, invalidResult.Outcome);

        var unauthHarness = CreateHarness(Guid.Empty, canMutateDomain: false);
        var unauthResult = await unauthHarness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );
        Assert.Equal(InventoryTurnOutcome.AuthenticationRequired, unauthResult.Outcome);

        Assert.Empty(harness.Meter.ReserveCalls);
        Assert.Empty(harness.Meter.SettleCalls);
        Assert.Empty(unauthHarness.Meter.ReserveCalls);
        Assert.Empty(harness.Discovery.RecordedCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task MaxModelStepsReachedAfterDiscovery_DoesNotReserveSecondCall()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20, maxModelSteps: 1)
        );

        Assert.Equal(InventoryTurnOutcome.IterationLimitExceeded, result.Outcome);
        Assert.Single(harness.Meter.ReserveCalls);
        Assert.Single(harness.Meter.SettleCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task TwoActorsAndMultipleTurns_PassDistinctTrustedOwnerAndCorrelation()
    {
        var actorOneHarness = CreateHarness(ownerOneId, canMutateDomain: true);
        var actorTwoHarness = CreateHarness(ownerTwoId, canMutateDomain: true);
        var corr1 = Guid.NewGuid();
        var corr2 = Guid.NewGuid();
        var corr3 = Guid.NewGuid();

        actorOneHarness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
        );
        actorOneHarness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        actorOneHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "a1t1",
                Usage: new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual)
            )
        );

        actorOneHarness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
        );
        actorOneHarness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        actorOneHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "a1t2",
                Usage: new InventoryTokenUsage(2, 0, InventoryTokenUsageKind.Actual)
            )
        );

        actorTwoHarness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay)
        );
        actorTwoHarness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        actorTwoHarness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "a2t1",
                Usage: new InventoryTokenUsage(3, 0, InventoryTokenUsageKind.Actual)
            )
        );

        var r1 = await actorOneHarness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId, corr1),
            CreateControls(totalTokenBudget: 15)
        );
        var r2 = await actorOneHarness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId, corr2),
            CreateControls(totalTokenBudget: 15)
        );
        var r3 = await actorTwoHarness.Handler.HandleAsync(
            CreateEnvelope(ownerTwoId, corr3),
            CreateControls(totalTokenBudget: 15)
        );

        Assert.Equal("a1t1", r1.ReplyText);
        Assert.Equal("a1t2", r2.ReplyText);
        Assert.Equal("a2t1", r3.ReplyText);

        Assert.Equal(
            [(ownerOneId, corr1, 15), (ownerOneId, corr2, 15)],
            actorOneHarness.Meter.ReserveCalls
        );
        Assert.Equal([(ownerTwoId, corr3, 15)], actorTwoHarness.Meter.ReserveCalls);
    }

    [Fact]
    public async Task ReReservesBeforeEveryModelCall_IncludingAfterZeroTokenStep()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Queries.DetailedHandler = (query, _) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(Items: [], Query: query, TotalRows: 0, HasMore: false)
                )
            );

        var attempt1 = Guid.NewGuid();
        var attempt2 = Guid.NewGuid();
        var attempt3 = Guid.NewGuid();
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(attempt1, 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(attempt2, 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(attempt3, 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "read-zero",
                    ToolName: InventoryToolNames.GetDetailed,
                    ArgumentsJson: "{}"
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: null,
                FinalText: "Zero token path done.",
                Usage: new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 10, maxModelSteps: 3)
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal(3, harness.Meter.ReserveCalls.Count);
        Assert.Equal([10, 10, 10], harness.Meter.ReserveCalls.Select(c => c.RequestedTokens));
        Assert.Equal(
            [attempt1, attempt2, attempt3],
            harness.Meter.SettleCalls.Select(c => c.Admission.AttemptId)
        );
        Assert.Equal([0L, 0L, 0L], harness.Meter.SettleCalls.Select(c => c.ChargedTokens));
    }

    [Fact]
    public async Task FailedAdmission_OnConcreteStep_SettlesDiscovery_ReturnsModelFailedWithoutStepIncrement()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Failed());

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        var result = await harness.Handler.HandleAsync(
            CreateEnvelope(ownerOneId),
            CreateControls(totalTokenBudget: 20)
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(3L, result.TokenUsage.ActualTokens);
        Assert.Single(harness.Meter.SettleCalls);
        Assert.Empty(harness.Model.RecordedCalls);
    }

    [Fact]
    public async Task Cancellation_DuringSettleThrow_PropagatesWithoutDispatchingReceipt()
    {
        var harness = CreateHarness(ownerOneId, canMutateDomain: true);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 20, usageDay));
        harness.Meter.EnqueueSettle(InventoryTokenSettlementStatus.Settled);
        harness.Meter.EnqueueReserve(InventoryTokenAdmission.Granted(Guid.NewGuid(), 10, usageDay));
        harness.Meter.EnqueueSettleStep((_, _, _, _) => throw new OperationCanceledException());

        harness.Discovery.EnqueueResult(
            new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroup,
                FinalText: null,
                Usage: new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual)
            )
        );
        harness.Model.EnqueueResult(
            new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: "rcpt-cancel-settle",
                    ToolName: InventoryToolNames.RecordReceipt,
                    ArgumentsJson: validReceiptJson
                ),
                FinalText: null,
                Usage: new InventoryTokenUsage(2, 1, InventoryTokenUsageKind.Actual)
            )
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Handler.HandleAsync(
                CreateEnvelope(ownerOneId),
                CreateControls(totalTokenBudget: 20, writesEnabled: true)
            )
        );
        Assert.Empty(harness.ReceiptCommands.ReceiptCalls);
    }

    private static MeteredTestHarness CreateHarness(
        Guid userId,
        bool canMutateDomain,
        List<string>? events = null
    )
    {
        var actor = new StubActorContext(userId, canMutateDomain);
        var binder = new InventoryToolBinder();
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();
        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);
        var model = new ScriptedInventoryTurnModel();
        var discovery = new ScriptedInventoryDomainDiscoveryModel();
        var meter = new ScriptedInventoryTokenMeter(events);
        var handler = new InventoryTextTurnHandler(
            actor,
            binder,
            adapter,
            canonicalQueries,
            model,
            discovery,
            meter
        );
        return new MeteredTestHarness(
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
        Guid? correlationId = null,
        string text = "Record 1 kg Pilsner"
    ) =>
        new(
            CorrelationId: correlationId ?? Guid.NewGuid(),
            ResolvedUserId: resolvedUserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: text,
            ConversationScope: validScope
        );

    private static InventoryTurnControls CreateControls(
        int totalTokenBudget,
        bool inventoryGroupEnabled = true,
        bool writesEnabled = false,
        int maxModelSteps = 3,
        int maxToolCalls = 2,
        bool canonicalGroupEnabled = true
    ) =>
        new(
            InventoryGroupEnabled: inventoryGroupEnabled,
            WritesEnabled: writesEnabled,
            MutationIdempotencyKey: writesEnabled ? serverIdempotencyKey : null,
            MaxModelSteps: maxModelSteps,
            MaxToolCalls: maxToolCalls,
            TotalTokenBudget: totalTokenBudget,
            CanonicalGroupEnabled: canonicalGroupEnabled
        );

    private static RecordInventoryReceiptResult CreateReceiptResult() =>
        new(
            OperationId: Guid.NewGuid(),
            InventoryItemId: Guid.NewGuid(),
            InventoryTransactionId: Guid.NewGuid(),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: DateTimeOffset.UtcNow,
            WasReplayed: false
        );

    private sealed class ScriptedInventoryTokenMeter(List<string>? events = null)
        : IInventoryTokenMeter
    {
        private readonly Queue<
            Func<Guid, Guid, int, CancellationToken, Task<InventoryTokenAdmission>>
        > reserveSteps = new();

        private readonly Queue<
            Func<
                Guid,
                InventoryTokenAdmission,
                long,
                CancellationToken,
                Task<InventoryTokenSettlementStatus>
            >
        > settleSteps = new();

        private readonly List<(
            Guid OwnerUserId,
            Guid CorrelationId,
            int RequestedTokens
        )> reserveCalls = [];

        private readonly List<(
            Guid OwnerUserId,
            InventoryTokenAdmission Admission,
            long ChargedTokens
        )> settleCalls = [];

        public IReadOnlyList<(
            Guid OwnerUserId,
            Guid CorrelationId,
            int RequestedTokens
        )> ReserveCalls => this.reserveCalls;

        public IReadOnlyList<(
            Guid OwnerUserId,
            InventoryTokenAdmission Admission,
            long ChargedTokens
        )> SettleCalls => this.settleCalls;

        public void EnqueueReserve(InventoryTokenAdmission admission) =>
            this.reserveSteps.Enqueue((_, _, _, _) => Task.FromResult(admission));

        public void EnqueueReserveStep(
            Func<Guid, Guid, int, CancellationToken, Task<InventoryTokenAdmission>> step
        ) => this.reserveSteps.Enqueue(step);

        public void EnqueueSettle(InventoryTokenSettlementStatus status) =>
            this.settleSteps.Enqueue((_, _, _, _) => Task.FromResult(status));

        public void EnqueueSettleStep(
            Func<
                Guid,
                InventoryTokenAdmission,
                long,
                CancellationToken,
                Task<InventoryTokenSettlementStatus>
            > step
        ) => this.settleSteps.Enqueue(step);

        public Task<InventoryTokenAdmission> ReserveAsync(
            Guid ownerUserId,
            Guid correlationId,
            int requestedTokens,
            CancellationToken cancellationToken = default
        )
        {
            events?.Add("reserve");
            this.reserveCalls.Add((ownerUserId, correlationId, requestedTokens));
            if (this.reserveSteps.Count == 0)
            {
                throw new InvalidOperationException("No scripted reserve step configured.");
            }

            return this.reserveSteps.Dequeue()(
                ownerUserId,
                correlationId,
                requestedTokens,
                cancellationToken
            );
        }

        public Task<InventoryTokenSettlementStatus> SettleAsync(
            Guid ownerUserId,
            InventoryTokenAdmission admission,
            long chargedTokens,
            CancellationToken cancellationToken = default
        )
        {
            events?.Add("settle");
            this.settleCalls.Add((ownerUserId, admission, chargedTokens));
            if (this.settleSteps.Count == 0)
            {
                throw new InvalidOperationException("No scripted settle step configured.");
            }

            return this.settleSteps.Dequeue()(
                ownerUserId,
                admission,
                chargedTokens,
                cancellationToken
            );
        }
    }

    private sealed class ScriptedInventoryDomainDiscoveryModel : IInventoryDomainDiscoveryModel
    {
        private readonly Queue<
            Func<
                InventoryDomainDiscoveryRequest,
                CancellationToken,
                Task<InventoryDomainDiscoveryResult>
            >
        > steps = new();

        private readonly List<(
            InventoryDomainDiscoveryRequest Request,
            CancellationToken Token
        )> recordedCalls = [];

        public IReadOnlyList<(
            InventoryDomainDiscoveryRequest Request,
            CancellationToken Token
        )> RecordedCalls => this.recordedCalls;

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
        )
        {
            this.recordedCalls.Add((request, cancellationToken));
            if (this.steps.Count == 0)
            {
                throw new InvalidOperationException("No scripted discovery step configured.");
            }

            return this.steps.Dequeue()(request, cancellationToken);
        }
    }

    private sealed record MeteredTestHarness(
        InventoryTextTurnHandler Handler,
        RecordingInventoryQueries Queries,
        RecordingInventoryPackageQueries PackageQueries,
        RecordingInventoryReceiptCommands ReceiptCommands,
        RecordingCanonicalIngredientQueries CanonicalQueries,
        ScriptedInventoryTurnModel Model,
        ScriptedInventoryDomainDiscoveryModel Discovery,
        ScriptedInventoryTokenMeter Meter
    );
}
