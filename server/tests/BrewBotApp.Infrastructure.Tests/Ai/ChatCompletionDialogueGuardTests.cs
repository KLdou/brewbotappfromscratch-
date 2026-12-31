using System.Text.Json;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionDialogueGuardTests
{
    [Fact]
    public async Task Wrong_package_proposal_is_rejected_without_dispatch_or_extra_request()
    {
        using var harness = new ChatCompletionDialogueHarness();
        harness.EnqueueSelectDomainResponse("call_disc_wp", "inventory", 110, 10);
        harness.EnqueueToolCallResponse(
            "call_hist_wrong_pkg",
            InventoryToolNames.ListPackageHistory,
            JsonSerializer.Serialize(
                new { packageId = ChatCompletionDialogueHarness.OtherPackageId.ToString("D") }
            ),
            130,
            18
        );

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope(
            "Покажи историю этой упаковки",
            new SelectedPackageTurnSelection(
                SelectedPackageId: ChatCompletionDialogueHarness.SelectedPackageId,
                KnownPackageIds:
                [
                    ChatCompletionDialogueHarness.OtherPackageId,
                    ChatCompletionDialogueHarness.SelectedPackageId,
                ]
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.InvalidPropertyValue, result.BindingErrorCode);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedContextConstraintMismatch,
            Assert.Single(result.ProposalTrace).Outcome
        );
        Assert.Empty(result.DispatchTrace);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(268, 0), result.TokenUsage);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);
        Assert.Equal(2, harness.Requests.Count);
        Assert.Equal([120L, 148L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Hidden_mutation_in_readonly_mode_is_rejected_despite_model_proposal()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: false);
        harness.EnqueueSelectDomainResponse("call_disc_ro", "inventory", 112, 11);
        harness.EnqueueToolCallResponse(
            "call_rcpt_ro",
            InventoryToolNames.RecordReceipt,
            JsonSerializer.Serialize(
                new
                {
                    originalName = "Pilsner",
                    amount = 1,
                    unit = "kg",
                    canonicalIngredientId = ChatCompletionDialogueHarness.PilsnerCanonicalId.ToString(
                        "D"
                    ),
                    ingredientKind = "Malt",
                }
            ),
            132,
            22
        );

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope(
            "Купил 1 кг солода Pilsner",
            new KnownIngredientTurnSelection(
                new InventoryKnownIngredient(
                    ChatCompletionDialogueHarness.PilsnerCanonicalId,
                    "Malt",
                    "Pilsner"
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls(writesEnabled: false)
        );

        Assert.Equal(InventoryTurnOutcome.ProposalRejected, result.Outcome);
        Assert.Equal(InventoryToolBindingErrorCode.ToolNotAvailable, result.BindingErrorCode);
        Assert.Equal(
            InventoryToolProposalOutcome.RejectedToolNotAvailable,
            Assert.Single(result.ProposalTrace).Outcome
        );
        Assert.Empty(result.DispatchTrace);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(277, 0), result.TokenUsage);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.CanonicalQueries.Calls);

        Assert.Equal(2, harness.Requests.Count);
        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.DoesNotContain(
            InventoryToolNames.RecordReceipt,
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );
        Assert.Equal([123L, 154L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Denied_identity_and_context_owner_mismatch_block_before_http_or_metering()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);

        var disallowedIdentity = ChatCompletionDialogueHarness.CreateEnvelope(
            "Сколько у меня Magnum?",
            isIdentityAllowed: false
        );
        var disallowedResult = await harness.Handler.HandleAsync(
            disallowedIdentity,
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        var ownerMismatch = ChatCompletionDialogueHarness.CreateEnvelope(
            "Сколько у меня Magnum?",
            selection: new KnownIngredientTurnSelection(
                new InventoryKnownIngredient(
                    ChatCompletionDialogueHarness.MagnumCanonicalId,
                    "Hop",
                    "Magnum"
                )
            ),
            contextOwnerUserId: ChatCompletionDialogueHarness.OtherUserId
        );
        var mismatchResult = await harness.Handler.HandleAsync(
            ownerMismatch,
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.PermissionDenied, disallowedResult.Outcome);
        Assert.Equal(InventoryTurnOutcome.PermissionDenied, mismatchResult.Outcome);
        Assert.Equal(0, disallowedResult.ModelStepsExecuted);
        Assert.Equal(0, mismatchResult.ModelStepsExecuted);
        Assert.Empty(harness.Requests);
        Assert.Empty(harness.Meter.ReserveCalls);
        Assert.Empty(harness.Meter.SettleCalls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);
    }

    [Fact]
    public async Task Exhausted_quota_before_discovery_and_before_step_stops_without_extra_requests()
    {
        using var discoveryHarness = new ChatCompletionDialogueHarness();
        discoveryHarness.Meter.EnqueueReserve(InventoryTokenAdmission.DeniedExhausted());

        var discoveryResult = await discoveryHarness.Handler.HandleAsync(
            ChatCompletionDialogueHarness.CreateEnvelope("Сколько у меня Magnum?"),
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, discoveryResult.Outcome);
        Assert.Equal(0, discoveryResult.ModelStepsExecuted);
        Assert.Equal(0, discoveryResult.ToolCallsDispatched);
        Assert.Equal(InventoryTurnTokenTotals.Zero, discoveryResult.TokenUsage);
        Assert.Empty(discoveryHarness.Requests);
        Assert.Single(discoveryHarness.Meter.ReserveCalls);
        Assert.Empty(discoveryHarness.Meter.SettleCalls);

        using var stepHarness = new ChatCompletionDialogueHarness();
        stepHarness.Meter.EnqueueReserve(
            InventoryTokenAdmission.Granted(
                Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001"),
                20000,
                ChatCompletionDialogueHarness.DefaultUsageDay
            )
        );
        stepHarness.Meter.EnqueueReserve(InventoryTokenAdmission.DeniedExhausted());
        stepHarness.EnqueueSelectDomainResponse("call_disc_exh", "inventory", 108, 12);

        var stepResult = await stepHarness.Handler.HandleAsync(
            ChatCompletionDialogueHarness.CreateEnvelope("Сколько у меня Magnum?"),
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TokenBudgetExhausted, stepResult.Outcome);
        Assert.Equal(1, stepResult.ModelStepsExecuted);
        Assert.Equal(0, stepResult.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(120, 0), stepResult.TokenUsage);
        Assert.Single(stepHarness.Requests);
        Assert.Equal(2, stepHarness.Meter.ReserveCalls.Count);
        Assert.Single(stepHarness.Meter.SettleCalls);
        Assert.Equal(120L, stepHarness.Meter.SettleCalls[0].ChargedTokens);
        Assert.Empty(stepHarness.InventoryQueries.DetailedCalls);
        Assert.Empty(stepHarness.ReceiptCommands.Calls);
    }

    [Fact]
    public async Task Malformed_multi_call_response_preserves_known_usage_and_dispatches_no_tools()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);
        harness.EnqueueSelectDomainResponse("call_disc_multi", "inventory", 105, 11);
        const string multiCallResponse = """
            {
              "object": "chat.completion",
              "choices": [{
                "index": 0,
                "finish_reason": "tool_calls",
                "message": {
                  "role": "assistant",
                  "content": null,
                  "tool_calls": [
                    {
                      "id": "call_multi_1",
                      "type": "function",
                      "function": {
                        "name": "inventory_get_detailed",
                        "arguments": "{}"
                      }
                    },
                    {
                      "id": "call_multi_2",
                      "type": "function",
                      "function": {
                        "name": "inventory_record_receipt",
                        "arguments": "{\"originalName\":\"Pilsner\",\"amount\":1,\"unit\":\"kg\"}"
                      }
                    }
                  ]
                }
              }],
              "usage": { "prompt_tokens": 130, "completion_tokens": 25, "total_tokens": 155 }
            }
            """;
        harness.EnqueueJsonResponse(multiCallResponse);

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope("Сколько у меня Magnum?");
        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, result.Outcome);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(271, 0), result.TokenUsage);
        Assert.Equal(2, harness.Requests.Count);
        Assert.Equal([116L, 155L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);
    }
}
