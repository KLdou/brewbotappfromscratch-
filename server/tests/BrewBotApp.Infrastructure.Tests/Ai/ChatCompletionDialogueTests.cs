using System.Text.Json;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionDialogueTests
{
    [Fact]
    public async Task Seed1_known_magnum_queries_exact_canonical_id_in_kg_and_replies_with_stock()
    {
        using var harness = new ChatCompletionDialogueHarness();
        harness.InventoryQueries.DetailedHandler = query =>
            QueryResult<InventoryDetailedPage>.Success(
                new InventoryDetailedPage(
                    Items:
                    [
                        new InventoryIngredientBalance(
                            new IngredientIdentity(
                                "Hop",
                                ChatCompletionDialogueHarness.MagnumCanonicalId
                            ),
                            ChatCompletionDialogueHarness.InternalInventoryItemIdCanary,
                            "Magnum",
                            "kg",
                            0.23m,
                            2
                        ),
                    ],
                    Query: query,
                    TotalRows: 1,
                    HasMore: false
                )
            );

        harness.EnqueueSelectDomainResponse("call_disc_magnum", "inventory", 120, 14);
        harness.EnqueueToolCallResponse(
            "call_stock_magnum",
            InventoryToolNames.GetDetailed,
            JsonSerializer.Serialize(
                new
                {
                    ingredients = new[]
                    {
                        new
                        {
                            canonicalIngredientId = ChatCompletionDialogueHarness.MagnumCanonicalId.ToString(
                                "D"
                            ),
                        },
                    },
                }
            ),
            140,
            22
        );
        harness.EnqueueTextResponse("У вас 0.23 кг Magnum (2 упаковки).", 180, 15);

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope(
            "Сколько у меня Magnum?",
            new KnownIngredientTurnSelection(
                new InventoryKnownIngredient(
                    ChatCompletionDialogueHarness.MagnumCanonicalId,
                    "Hop",
                    "Magnum"
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("У вас 0.23 кг Magnum (2 упаковки).", result.ReplyText);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(491, 0), result.TokenUsage);

        Assert.Single(harness.InventoryQueries.DetailedCalls);
        var filter = Assert.Single(harness.InventoryQueries.DetailedCalls[0].Ingredients!);
        Assert.Equal(ChatCompletionDialogueHarness.MagnumCanonicalId, filter.CanonicalIngredientId);
        Assert.Null(filter.IngredientKind);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);

        Assert.Equal(3, harness.Requests.Count);
        ChatCompletionDialogueHarness.AssertAllRequestsDistinct(harness.Requests);
        foreach (var request in harness.Requests)
        {
            ChatCompletionDialogueHarness.AssertWireBasics(request);
        }

        using var discoveryDoc = harness.Requests[0].ParseBody();
        Assert.Equal(
            ["select_domain"],
            ChatCompletionDialogueHarness.ReadToolNames(discoveryDoc.RootElement)
        );
        Assert.Equal(
            ["inventory"],
            ChatCompletionDialogueHarness.ReadSelectDomainEnum(discoveryDoc.RootElement)
        );
        using var discoveryUser = ChatCompletionDialogueHarness.ParseUserContent(
            discoveryDoc.RootElement
        );
        Assert.Equal(
            "knownIngredient",
            discoveryUser.RootElement.GetProperty("context").GetProperty("kind").GetString()
        );
        Assert.Equal(
            ChatCompletionDialogueHarness.MagnumCanonicalId.ToString("D"),
            discoveryUser
                .RootElement.GetProperty("context")
                .GetProperty("ingredient")
                .GetProperty("canonicalIngredientId")
                .GetString()
        );

        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.Equal(
            [InventoryToolNames.GetDetailed],
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );
        Assert.Equal(2, step1Doc.RootElement.GetProperty("messages").GetArrayLength());

        using var step2Doc = harness.Requests[2].ParseBody();
        Assert.Equal(
            [InventoryToolNames.GetDetailed],
            ChatCompletionDialogueHarness.ReadToolNames(step2Doc.RootElement)
        );
        Assert.Equal(4, step2Doc.RootElement.GetProperty("messages").GetArrayLength());
        var pair = ChatCompletionDialogueHarness.ReadObservationPair(step2Doc.RootElement, 2);
        Assert.Equal("call_stock_magnum", pair.CallId);
        Assert.Equal("call_stock_magnum", pair.ToolCallId);
        Assert.Equal(InventoryToolNames.GetDetailed, pair.ToolName);
        using var obsJson = JsonDocument.Parse(pair.Content);
        var item = obsJson.RootElement.GetProperty("items")[0];
        Assert.Equal(
            ChatCompletionDialogueHarness.MagnumCanonicalId.ToString("D"),
            item.GetProperty("ingredient").GetProperty("canonicalIngredientId").GetString()
        );
        Assert.Equal(0.23m, item.GetProperty("amount").GetDecimal());
        Assert.Equal("kg", item.GetProperty("unit").GetString());
        Assert.False(item.TryGetProperty("inventoryItemId", out _));
        Assert.DoesNotContain(
            ChatCompletionDialogueHarness.InternalInventoryItemIdCanary.ToString("D"),
            pair.Content
        );

        Assert.Equal(
            [
                "reserve",
                "http",
                "settle",
                "reserve",
                "http",
                "settle",
                "inventory:detailed",
                "reserve",
                "http",
                "settle",
            ],
            harness.Events
        );
        Assert.Equal([134L, 162L, 195L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Seed2_selected_package_reads_history_by_exact_package_and_strips_internal_fields()
    {
        using var harness = new ChatCompletionDialogueHarness();
        var occurredAt = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var createdAt = new DateTimeOffset(2026, 12, 20, 10, 1, 0, TimeSpan.Zero);
        var movementId = Guid.Parse("77777777-0000-0000-0000-000000000001");
        var operationId = Guid.Parse("77777777-0000-0000-0000-000000000002");

        harness.PackageQueries.HistoryHandler = query =>
            QueryResult<InventoryPackageHistoryPage>.Success(
                new InventoryPackageHistoryPage(
                    PackageId: query.PackageId,
                    Unit: "g",
                    Items:
                    [
                        new InventoryPackageMovement(
                            Id: movementId,
                            PackageId: query.PackageId,
                            OperationId: operationId,
                            Kind: "Receipt",
                            AmountDelta: 130m,
                            Unit: "g",
                            Reason: ChatCompletionDialogueHarness.SecretInternalReasonCanary,
                            OccurredAt: occurredAt,
                            CreatedAt: createdAt,
                            CorrectionOfId: null
                        ),
                    ],
                    Query: query,
                    TotalRows: 1,
                    HasMore: false
                )
            );

        harness.EnqueueSelectDomainResponse("call_disc_pkg", "inventory", 115, 12);
        harness.EnqueueToolCallResponse(
            "call_hist_pkg",
            InventoryToolNames.ListPackageHistory,
            JsonSerializer.Serialize(
                new { packageId = ChatCompletionDialogueHarness.SelectedPackageId.ToString("D") }
            ),
            135,
            19
        );
        harness.EnqueueTextResponse(
            $"История упаковки {ChatCompletionDialogueHarness.SelectedPackageId:D}: Receipt +130 г.",
            175,
            16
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

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Contains(
            ChatCompletionDialogueHarness.SelectedPackageId.ToString("D"),
            result.ReplyText
        );
        Assert.Contains("130 г", result.ReplyText);
        Assert.Equal(3, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(472, 0), result.TokenUsage);

        var recordedQuery = Assert.Single(harness.PackageQueries.HistoryCalls);
        Assert.Equal(ChatCompletionDialogueHarness.SelectedPackageId, recordedQuery.PackageId);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);

        Assert.Equal(3, harness.Requests.Count);
        using var discoveryDoc = harness.Requests[0].ParseBody();
        Assert.Equal(
            ["inventory"],
            ChatCompletionDialogueHarness.ReadSelectDomainEnum(discoveryDoc.RootElement)
        );
        using var discoveryUser = ChatCompletionDialogueHarness.ParseUserContent(
            discoveryDoc.RootElement
        );
        Assert.Equal(
            "selectedPackage",
            discoveryUser.RootElement.GetProperty("context").GetProperty("kind").GetString()
        );
        Assert.Equal(
            ChatCompletionDialogueHarness.SelectedPackageId.ToString("D"),
            discoveryUser
                .RootElement.GetProperty("context")
                .GetProperty("selectedPackageId")
                .GetString()
        );

        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.Equal(
            [InventoryToolNames.ListPackageHistory],
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );

        using var step2Doc = harness.Requests[2].ParseBody();
        var pair = ChatCompletionDialogueHarness.ReadObservationPair(step2Doc.RootElement, 2);
        Assert.Equal("call_hist_pkg", pair.CallId);
        Assert.Equal("call_hist_pkg", pair.ToolCallId);
        Assert.Equal(InventoryToolNames.ListPackageHistory, pair.ToolName);
        Assert.DoesNotContain(
            ChatCompletionDialogueHarness.SecretInternalReasonCanary,
            pair.Content
        );
        Assert.DoesNotContain(movementId.ToString("D"), pair.Content);
        Assert.DoesNotContain(operationId.ToString("D"), pair.Content);
        using var obsDoc = JsonDocument.Parse(pair.Content);
        Assert.Equal(
            ChatCompletionDialogueHarness.SelectedPackageId.ToString("D"),
            obsDoc.RootElement.GetProperty("packageId").GetString()
        );
        Assert.Equal(
            130m,
            obsDoc.RootElement.GetProperty("items")[0].GetProperty("amountDelta").GetDecimal()
        );
        Assert.Equal(
            "g",
            obsDoc.RootElement.GetProperty("items")[0].GetProperty("unit").GetString()
        );
        Assert.Equal([127L, 154L, 191L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Seed3_standalone_pilsner_receipt_commits_once_with_server_key_and_no_model_followup()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);
        var committed = new RecordInventoryReceiptResult(
            OperationId: Guid.Parse("55555555-0000-0000-0000-000000000001"),
            InventoryItemId: Guid.Parse("55555555-0000-0000-0000-000000000002"),
            InventoryTransactionId: Guid.Parse("55555555-0000-0000-0000-000000000003"),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: new DateTimeOffset(2026, 12, 31, 6, 0, 0, TimeSpan.Zero),
            WasReplayed: false
        );
        harness.ReceiptCommands.ReceiptHandler = _ =>
            CommandResult<RecordInventoryReceiptResult>.Success(committed);

        harness.EnqueueSelectDomainResponse("call_disc_rcpt", "inventory", 125, 13);
        harness.EnqueueToolCallResponse(
            "call_rcpt_pilsner",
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
            145,
            25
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
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Equal(committed, result.CommittedReceipt);
        Assert.Null(result.ReplyText);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(1, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(308, 0), result.TokenUsage);

        var command = Assert.Single(harness.ReceiptCommands.Calls);
        Assert.Equal(ChatCompletionDialogueHarness.ServerIdempotencyKey, command.IdempotencyKey);
        Assert.Equal("Pilsner", command.OriginalName);
        Assert.Equal(1m, command.Amount);
        Assert.Equal("kg", command.Unit);
        Assert.Equal(
            ChatCompletionDialogueHarness.PilsnerCanonicalId,
            command.CanonicalIngredientId
        );
        Assert.Equal("Malt", command.IngredientKind);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.CanonicalQueries.Calls);

        Assert.Equal(2, harness.Requests.Count);
        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.Equal(
            [InventoryToolNames.GetDetailed, InventoryToolNames.RecordReceipt],
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );
        Assert.Equal(
            ["reserve", "http", "settle", "reserve", "http", "settle", "inventory:receipt"],
            harness.Events
        );
        Assert.Equal([138L, 170L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Seed3_pending_receipt_clarification_projection_narrows_to_receipt_tool_only()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);
        var committed = new RecordInventoryReceiptResult(
            OperationId: Guid.Parse("55555555-0000-0000-0000-000000000011"),
            InventoryItemId: Guid.Parse("55555555-0000-0000-0000-000000000012"),
            InventoryTransactionId: Guid.Parse("55555555-0000-0000-0000-000000000013"),
            ReceivedAmount: 1m,
            Unit: "kg",
            CommittedAt: new DateTimeOffset(2026, 12, 31, 6, 5, 0, TimeSpan.Zero),
            WasReplayed: false
        );
        harness.ReceiptCommands.ReceiptHandler = _ =>
            CommandResult<RecordInventoryReceiptResult>.Success(committed);

        harness.EnqueueSelectDomainResponse("call_disc_pending", "inventory", 118, 12);
        harness.EnqueueToolCallResponse(
            "call_rcpt_pending",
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
            138,
            24
        );

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope(
            "1 кг",
            new PendingReceiptClarificationTurnSelection(
                new InventoryKnownIngredient(
                    ChatCompletionDialogueHarness.PilsnerCanonicalId,
                    "Malt",
                    "Pilsner"
                )
            )
        );

        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.ReceiptCommitted, result.Outcome);
        Assert.Equal(committed, result.CommittedReceipt);
        Assert.Equal(2, harness.Requests.Count);
        using var discoveryDoc = harness.Requests[0].ParseBody();
        using var discoveryUser = ChatCompletionDialogueHarness.ParseUserContent(
            discoveryDoc.RootElement
        );
        Assert.Equal(
            "pendingReceiptClarification",
            discoveryUser.RootElement.GetProperty("context").GetProperty("kind").GetString()
        );
        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.Equal(
            [InventoryToolNames.RecordReceipt],
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );
        var command = Assert.Single(harness.ReceiptCommands.Calls);
        Assert.Equal(ChatCompletionDialogueHarness.ServerIdempotencyKey, command.IdempotencyKey);
        Assert.Equal(1m, command.Amount);
        Assert.Equal("kg", command.Unit);
    }

    [Fact]
    public async Task Seed3_failed_receipt_command_never_reports_successful_commit_or_calls_followup_model()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);
        var commandError = new CommandError(CommandFailureKind.Conflict, "idempotency conflict");
        harness.ReceiptCommands.ReceiptHandler = _ =>
            CommandResult<RecordInventoryReceiptResult>.Failure(commandError);

        harness.EnqueueSelectDomainResponse("call_disc_fail", "inventory", 120, 12);
        harness.EnqueueToolCallResponse(
            "call_rcpt_fail",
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
            140,
            24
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
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, result.Outcome);
        Assert.Null(result.CommittedReceipt);
        Assert.Null(result.ReplyText);
        Assert.Equal(commandError, result.CommandError);
        Assert.Equal(2, harness.Requests.Count);
        Assert.Single(harness.ReceiptCommands.Calls);
        Assert.Equal(
            InventoryToolDispatchOutcome.ApplicationFailed,
            Assert.Single(result.DispatchTrace).Outcome
        );
        Assert.Equal([132L, 164L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Seed4_missing_quantity_and_unit_returns_clarification_without_write()
    {
        using var harness = new ChatCompletionDialogueHarness(canMutateDomain: true);
        harness.EnqueueSelectDomainResponse("call_disc_missing", "inventory", 112, 11);
        harness.EnqueueTextResponse("Сколько Pilsner купили и в каких единицах?", 132, 14);

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope(
            "Купил Pilsner",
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
            ChatCompletionDialogueHarness.CreateControls(
                writesEnabled: true,
                mutationIdempotencyKey: ChatCompletionDialogueHarness.ServerIdempotencyKey
            )
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Сколько Pilsner купили и в каких единицах?", result.ReplyText);
        Assert.Null(result.CommittedReceipt);
        Assert.Equal(2, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(269, 0), result.TokenUsage);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.CanonicalQueries.Calls);
        Assert.Equal(2, harness.Requests.Count);
        Assert.Equal([123L, 146L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Seed5_thanks_replies_directly_at_discovery_without_domain_tool()
    {
        using var harness = new ChatCompletionDialogueHarness();
        harness.EnqueueTextResponse("Пожалуйста! Обращайтесь, если что-то понадобится.", 98, 12);

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope("Спасибо");

        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Equal("Пожалуйста! Обращайтесь, если что-то понадобится.", result.ReplyText);
        Assert.Equal(1, result.ModelStepsExecuted);
        Assert.Equal(0, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(110, 0), result.TokenUsage);
        Assert.Empty(harness.InventoryQueries.DetailedCalls);
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);
        Assert.Empty(harness.CanonicalQueries.Calls);

        var request = Assert.Single(harness.Requests);
        ChatCompletionDialogueHarness.AssertWireBasics(request);
        using var doc = request.ParseBody();
        Assert.Equal(
            ["select_domain"],
            ChatCompletionDialogueHarness.ReadToolNames(doc.RootElement)
        );
        Assert.Equal(
            ["inventory", "canonical"],
            ChatCompletionDialogueHarness.ReadSelectDomainEnum(doc.RootElement)
        );
        Assert.Equal([110L], harness.Meter.SettleCalls.Select(x => x.ChargedTokens));
    }

    [Fact]
    public async Task Unresolved_magnum_discovers_inventory_resolves_canonical_then_narrows_and_replays_paired_observations()
    {
        using var harness = new ChatCompletionDialogueHarness();
        harness.CanonicalQueries.SearchHandler = query =>
            QueryResult<CanonicalIngredientSearchPage>.Success(
                new CanonicalIngredientSearchPage(
                    Items:
                    [
                        new CanonicalIngredientCandidate(
                            new IngredientIdentity(
                                "Hop",
                                ChatCompletionDialogueHarness.MagnumCanonicalId
                            ),
                            "Magnum",
                            ParentIngredient: null,
                            ParentName: null,
                            IsActive: true
                        ),
                    ],
                    Query: query,
                    TotalRows: 1,
                    HasMore: false,
                    MatchStatus: CanonicalIngredientMatchStatus.Unique
                )
            );
        harness.InventoryQueries.DetailedHandler = query =>
            QueryResult<InventoryDetailedPage>.Success(
                new InventoryDetailedPage(
                    Items:
                    [
                        new InventoryIngredientBalance(
                            new IngredientIdentity(
                                "Hop",
                                ChatCompletionDialogueHarness.MagnumCanonicalId
                            ),
                            ChatCompletionDialogueHarness.InternalInventoryItemIdCanary,
                            "Magnum",
                            "g",
                            230m,
                            2
                        ),
                    ],
                    Query: query,
                    TotalRows: 1,
                    HasMore: false
                )
            );

        harness.EnqueueSelectDomainResponse("call_d_unres", "inventory", 110, 12);
        harness.EnqueueToolCallResponse(
            "call_c_unres",
            InventoryToolNames.CanonicalSearchIngredients,
            """{"text":"Magnum"}""",
            150,
            18
        );
        harness.EnqueueToolCallResponse(
            "call_s_unres",
            InventoryToolNames.GetDetailed,
            JsonSerializer.Serialize(
                new
                {
                    ingredients = new[]
                    {
                        new
                        {
                            canonicalIngredientId = ChatCompletionDialogueHarness.MagnumCanonicalId.ToString(
                                "D"
                            ),
                        },
                    },
                }
            ),
            190,
            20
        );
        harness.EnqueueTextResponse("У вас 230 г Magnum (2 упаковки).", 220, 16);

        var envelope = ChatCompletionDialogueHarness.CreateEnvelope("Сколько у меня Magnum?");
        var result = await harness.Handler.HandleAsync(
            envelope,
            ChatCompletionDialogueHarness.CreateControls()
        );

        Assert.Equal(InventoryTurnOutcome.TextReply, result.Outcome);
        Assert.Contains("230 г", result.ReplyText);
        Assert.Equal(4, result.ModelStepsExecuted);
        Assert.Equal(2, result.ToolCallsDispatched);
        Assert.Equal(new InventoryTurnTokenTotals(736, 0), result.TokenUsage);

        var canonicalQuery = Assert.Single(harness.CanonicalQueries.Calls);
        Assert.Equal("Magnum", canonicalQuery.Text);
        var detailedQuery = Assert.Single(harness.InventoryQueries.DetailedCalls);
        var detailedFilter = Assert.Single(detailedQuery.Ingredients!);
        Assert.Equal(
            ChatCompletionDialogueHarness.MagnumCanonicalId,
            detailedFilter.CanonicalIngredientId
        );
        Assert.Empty(harness.PackageQueries.HistoryCalls);
        Assert.Empty(harness.ReceiptCommands.Calls);

        Assert.Equal(4, harness.Requests.Count);
        ChatCompletionDialogueHarness.AssertAllRequestsDistinct(harness.Requests);

        using var discoveryDoc = harness.Requests[0].ParseBody();
        Assert.Equal(
            ["select_domain"],
            ChatCompletionDialogueHarness.ReadToolNames(discoveryDoc.RootElement)
        );
        Assert.Equal(
            ["inventory", "canonical"],
            ChatCompletionDialogueHarness.ReadSelectDomainEnum(discoveryDoc.RootElement)
        );
        using var discoveryUser = ChatCompletionDialogueHarness.ParseUserContent(
            discoveryDoc.RootElement
        );
        Assert.False(discoveryUser.RootElement.TryGetProperty("context", out _));

        using var step1Doc = harness.Requests[1].ParseBody();
        Assert.Equal(
            [
                InventoryToolNames.GetDetailed,
                InventoryToolNames.ListPackageHistory,
                InventoryToolNames.CanonicalSearchIngredients,
            ],
            ChatCompletionDialogueHarness.ReadToolNames(step1Doc.RootElement)
        );
        Assert.Equal(2, step1Doc.RootElement.GetProperty("messages").GetArrayLength());

        using var step2Doc = harness.Requests[2].ParseBody();
        Assert.Equal(
            [InventoryToolNames.GetDetailed],
            ChatCompletionDialogueHarness.ReadToolNames(step2Doc.RootElement)
        );
        Assert.Equal(4, step2Doc.RootElement.GetProperty("messages").GetArrayLength());
        var canonicalPairStep2 = ChatCompletionDialogueHarness.ReadObservationPair(
            step2Doc.RootElement,
            2
        );
        Assert.Equal("call_c_unres", canonicalPairStep2.CallId);
        Assert.Equal("call_c_unres", canonicalPairStep2.ToolCallId);
        Assert.Equal(InventoryToolNames.CanonicalSearchIngredients, canonicalPairStep2.ToolName);

        using var step3Doc = harness.Requests[3].ParseBody();
        Assert.Equal(
            [InventoryToolNames.GetDetailed],
            ChatCompletionDialogueHarness.ReadToolNames(step3Doc.RootElement)
        );
        Assert.Equal(6, step3Doc.RootElement.GetProperty("messages").GetArrayLength());
        var canonicalPairStep3 = ChatCompletionDialogueHarness.ReadObservationPair(
            step3Doc.RootElement,
            2
        );
        var stockPairStep3 = ChatCompletionDialogueHarness.ReadObservationPair(
            step3Doc.RootElement,
            4
        );
        Assert.Equal("call_c_unres", canonicalPairStep3.CallId);
        Assert.Equal("call_c_unres", canonicalPairStep3.ToolCallId);
        Assert.Equal(InventoryToolNames.CanonicalSearchIngredients, canonicalPairStep3.ToolName);
        Assert.Equal("call_s_unres", stockPairStep3.CallId);
        Assert.Equal("call_s_unres", stockPairStep3.ToolCallId);
        Assert.Equal(InventoryToolNames.GetDetailed, stockPairStep3.ToolName);

        using var stockObs = JsonDocument.Parse(stockPairStep3.Content);
        var stockItem = stockObs.RootElement.GetProperty("items")[0];
        Assert.Equal(230m, stockItem.GetProperty("amount").GetDecimal());
        Assert.Equal("g", stockItem.GetProperty("unit").GetString());
        Assert.DoesNotContain(
            ChatCompletionDialogueHarness.InternalInventoryItemIdCanary.ToString("D"),
            stockPairStep3.Content
        );

        Assert.Equal(
            [
                "reserve",
                "http",
                "settle",
                "reserve",
                "http",
                "settle",
                "canonical:search",
                "reserve",
                "http",
                "settle",
                "inventory:detailed",
                "reserve",
                "http",
                "settle",
            ],
            harness.Events
        );
        Assert.Equal(
            [20000, 19878, 19710, 19500],
            harness.Meter.ReserveCalls.Select(x => x.RequestedTokens)
        );
        Assert.Equal(
            [122L, 168L, 210L, 236L],
            harness.Meter.SettleCalls.Select(x => x.ChargedTokens)
        );
    }
}
