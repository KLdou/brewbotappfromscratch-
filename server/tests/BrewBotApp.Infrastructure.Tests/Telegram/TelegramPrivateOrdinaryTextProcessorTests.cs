using System.Reflection;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramPrivateOrdinaryTextProcessorTests
{
    private const string botKey = "brew-bot";
    private const string otherBotKey = "other-bot";
    private const string inventoryGroupName = "inventory";
    private const string canonicalGroupName = "canonical";
    private const long senderUserId = 770001L;
    private const long otherSenderUserId = 770002L;
    private const long telegramMessageId = 91001L;
    private const long otherTelegramMessageId = 91002L;
    private const string secretText = "SECRET_PROVIDER_TOKEN_XYZ_987";

    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid userB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid identityA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid inboxId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid otherInboxId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid leaseToken = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid messageId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid conversationId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
    );
    private static readonly Guid ingredientId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateOnly usageDay = new(2026, 12, 31);
    private static readonly TimeSpan leaseDuration = TimeSpan.FromMinutes(2);
    private static readonly DateTimeOffset leaseUntil = new(2026, 12, 31, 18, 0, 0, TimeSpan.Zero);
    private static readonly TelegramOrdinaryTextBudgets defaultBudgets = new(
        maxModelSteps: 4,
        maxToolCalls: 2,
        turnTokenBudget: 1000,
        dailyTokenLimit: 2500
    );

    [Fact]
    public void Type_and_budgets_enforce_internal_visibility_and_positive_immutable_values()
    {
        Assert.False(typeof(TelegramPrivateOrdinaryTextProcessor).IsPublic);
        Assert.False(typeof(TelegramOrdinaryTextBudgets).IsPublic);

        var ctor = Assert.Single(
            typeof(TelegramPrivateOrdinaryTextProcessor).GetConstructors(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            )
        );
        Assert.Equal(
            [typeof(IServiceScopeFactory), typeof(TelegramOrdinaryTextBudgets)],
            ctor.GetParameters().Select(p => p.ParameterType).ToArray()
        );

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(0, 2, 100, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(-1, 2, 100, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, 0, 100, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, -1, 100, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, 2, 0, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, 2, -5, 200)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, 2, 100, 0)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextBudgets(2, 2, 100, -10)
        );

        Assert.Throws<ArgumentNullException>(() =>
            new TelegramPrivateOrdinaryTextProcessor(null!, defaultBudgets)
        );
        using var emptyProvider = new ServiceCollection().BuildServiceProvider();
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramPrivateOrdinaryTextProcessor(
                emptyProvider.GetRequiredService<IServiceScopeFactory>(),
                null!
            )
        );
    }

    [Fact]
    public async Task TryProcessAndStageAsync_runs_happy_discovery_inventory_read_meter_settlement_and_staging_in_isolated_scopes()
    {
        const string untrimmedText = "  Сколько осталось пилснера?  ";
        var events = new List<string>();
        var bindReceipt = CreateBindReceipt();
        var appendReceipt = CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted);
        var bound = CreateBoundMessage(untrimmedText);

        var claim = new ScriptedClaimRepo(CreateClaimFence(), events);
        var bind = new ScriptedBindRepo(bindReceipt, events);
        var append = new ScriptedAppendRepo(appendReceipt, events);
        var reader = new ScriptedBoundReader(events, bound, bound);
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var adapter = new RecordingInventoryToolAdapter(events, CreateDetailedPage());
        var canonical = new RecordingCanonicalQueries(events);

        InventoryDomainDiscoveryRequest? capturedDiscovery = null;
        var capturedTurnRequests = new List<InventoryTurnModelRequest>();
        var observedActorBeforeAdapter = Guid.Empty;
        var observedCanMutate = true;

        var discovery = new ScriptedDiscoveryModel(req =>
        {
            events.Add("discovery");
            capturedDiscovery = req;
            return new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroupName,
                FinalText: null,
                Usage: new InventoryTokenUsage(60, 20, InventoryTokenUsageKind.Actual)
            );
        });

        var turnModel = new ScriptedTurnModel(
            (req, callIndex) =>
            {
                events.Add($"model:{callIndex}");
                capturedTurnRequests.Add(req);
                if (callIndex == 0)
                {
                    return new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            "call-1",
                            InventoryToolNames.GetDetailed,
                            """{"offset":0,"limit":50}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(100, 30, InventoryTokenUsageKind.Actual)
                    );
                }

                return new InventoryTurnModelStepResult(
                    Proposal: null,
                    FinalText: "На складе пилснер: 5 кг.",
                    Usage: new InventoryTokenUsage(120, 40, InventoryTokenUsageKind.Actual)
                );
            }
        );

        await using var provider = BuildOfflineProvider(
            claim,
            bind,
            append,
            reader,
            staging,
            quota,
            adapter,
            canonical,
            discovery,
            turnModel,
            onAdapterResolved: actor =>
            {
                events.Add("resolve-adapter");
                observedActorBeforeAdapter = actor.UserId;
                observedCanMutate = actor.CanMutateDomain;
            },
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        var staged = await processor.TryProcessAndStageAsync(
            botKey,
            inboxId,
            leaseDuration,
            inventoryGroupEnabled: true
        );

        Assert.True(staged);
        Assert.Equal(userA, observedActorBeforeAdapter);
        Assert.False(observedCanMutate);

        Assert.NotNull(capturedDiscovery);
        Assert.Equal(inboxId, capturedDiscovery.CorrelationId);
        Assert.Equal(untrimmedText, capturedDiscovery.UserText);
        Assert.Equal(1000, capturedDiscovery.RemainingTokenBudget);
        Assert.Equal(
            [inventoryGroupName, canonicalGroupName],
            capturedDiscovery.AvailableDomains.Select(d => d.Name).ToArray()
        );
        Assert.Null(capturedDiscovery.Context);

        Assert.Equal(2, capturedTurnRequests.Count);
        Assert.Equal(untrimmedText, capturedTurnRequests[0].UserText);
        Assert.Equal(920, capturedTurnRequests[0].RemainingTokenBudget);
        Assert.Equal(790, capturedTurnRequests[1].RemainingTokenBudget);
        Assert.DoesNotContain(
            capturedTurnRequests[0].AvailableTools,
            t => t.IsMutation || t.Name == InventoryToolNames.RecordReceipt
        );
        Assert.Single(capturedTurnRequests[1].ToolObservations);
        Assert.IsType<InventoryDetailedToolObservation>(
            capturedTurnRequests[1].ToolObservations[0]
        );

        Assert.Equal(1, adapter.GetDetailedCalls);
        Assert.Equal(0, adapter.ListHistoryCalls);
        Assert.Equal(0, adapter.RecordReceiptCalls);

        Assert.Equal(3, quota.Reserves.Count);
        Assert.All(quota.Reserves, r => Assert.Equal(userA, r.OwnerId));
        Assert.All(quota.Reserves, r => Assert.Equal(inboxId, r.CorrelationId));
        Assert.All(quota.Reserves, r => Assert.Equal(AiQuotaResource.Tokens, r.Resource));
        Assert.All(quota.Reserves, r => Assert.Equal(defaultBudgets.DailyTokenLimit, r.DailyLimit));
        Assert.Equal([1000, 920, 790], quota.Reserves.Select(r => r.RequestedUnits).ToArray());
        Assert.Equal([80L, 130L, 160L], quota.Settlements.Select(s => s.ChargedUnits).ToArray());
        Assert.Equal(
            quota.Reserves.Select(r => r.AttemptId).ToArray(),
            quota.Settlements.Select(s => s.AttemptId).ToArray()
        );

        Assert.Equal(
            [
                "claim",
                "bind",
                "append",
                "bound-read:0",
                "resolve-adapter",
                "quota-reserve:0",
                "discovery",
                "quota-settle:0",
                "quota-reserve:1",
                "model:0",
                "quota-settle:1",
                "tool-get-detailed",
                "quota-reserve:2",
                "model:1",
                "quota-settle:2",
                "bound-read:1",
                "stage",
            ],
            events
        );

        var stageCall = Assert.Single(staging.StageCalls);
        Assert.Equal(botKey, stageCall.BotKey);
        Assert.Equal(bindReceipt, stageCall.BindReceipt);
        Assert.Equal(appendReceipt, stageCall.AppendReceipt);
        Assert.Equal("На складе пилснер: 5 кг.", stageCall.PlainText);
        Assert.Empty(staging.DuplicateCalls);

        // Verify isolated scopes for each operation (no shared scope across model calls).
        Assert.Equal(
            12,
            claim
                .DistinctScopeIds.Concat(bind.DistinctScopeIds)
                .Concat(append.DistinctScopeIds)
                .Concat(reader.DistinctScopeIds)
                .Concat(quota.DistinctScopeIds)
                .Concat(staging.DistinctScopeIds)
                .Distinct()
                .Count()
        );
    }

    [Fact]
    public async Task TryProcessAndStageAsync_same_inbox_is_processed_and_staged()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var discovery = new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
            SelectedDomain: null,
            FinalText: "Уточните, какой солод вас интересует.",
            Usage: new InventoryTokenUsage(25, 10, InventoryTokenUsageKind.Actual)
        ));

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.SameInbox),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            discovery,
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected turn")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Single(staging.StageCalls);
        Assert.Empty(staging.DuplicateCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TryProcessAndStageAsync_duplicate_update_completes_duplicate_without_bound_read_meter_or_model(
        bool duplicateStoreResult
    )
    {
        var events = new List<string>();
        var bindReceipt = CreateBindReceipt();
        var appendReceipt = CreateAppendReceipt(
            TelegramConversationAppendDisposition.DuplicateUpdate
        );
        var reader = new ScriptedBoundReader(events);
        var staging = new ScriptedStagingStore(events, duplicateResult: duplicateStoreResult);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var adapter = new RecordingInventoryToolAdapter(events, CreateDetailedPage());
        var discoveryCalls = 0;
        var modelCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(bindReceipt, events),
            new ScriptedAppendRepo(appendReceipt, events),
            reader,
            staging,
            quota,
            adapter,
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new InvalidOperationException("Discovery must not be called.");
            }),
            new ScriptedTurnModel(
                (_, _) =>
                {
                    modelCalls++;
                    throw new InvalidOperationException("Model must not be called.");
                }
            ),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        var result = await processor.TryProcessAndStageAsync(
            botKey,
            inboxId,
            leaseDuration,
            inventoryGroupEnabled: true
        );

        Assert.Equal(duplicateStoreResult, result);
        Assert.Equal(["claim", "bind", "append", "complete-duplicate"], events);
        Assert.Equal(0, reader.Calls);
        Assert.Equal(0, discoveryCalls);
        Assert.Equal(0, modelCalls);
        Assert.Empty(quota.Reserves);
        Assert.Equal(0, adapter.GetDetailedCalls);
        Assert.Equal(0, adapter.RecordReceiptCalls);
        var duplicateCall = Assert.Single(staging.DuplicateCalls);
        Assert.Equal(botKey, duplicateCall.BotKey);
        Assert.Equal(bindReceipt, duplicateCall.BindReceipt);
        Assert.Equal(appendReceipt, duplicateCall.AppendReceipt);
        Assert.Empty(staging.StageCalls);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_rejects_write_proposal_without_write_schema_or_mutation()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Запиши приход 5 кг пилснера");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var adapter = new RecordingInventoryToolAdapter(events, CreateDetailedPage());
        IReadOnlyList<ToolDefinition>? offeredTools = null;

        var discovery = new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
            SelectedDomain: inventoryGroupName,
            FinalText: null,
            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
        ));

        var turnModel = new ScriptedTurnModel(
            (req, _) =>
            {
                offeredTools = req.AvailableTools;
                return new InventoryTurnModelStepResult(
                    Proposal: new InventoryToolCallProposal(
                        "mut-1",
                        InventoryToolNames.RecordReceipt,
                        """{"canonicalIngredientId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","quantity":5,"unit":"kg"}"""
                    ),
                    FinalText: null,
                    Usage: new InventoryTokenUsage(30, 20, InventoryTokenUsageKind.Actual)
                );
            }
        );

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            adapter,
            new RecordingCanonicalQueries(events),
            discovery,
            turnModel,
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.NotNull(offeredTools);
        Assert.DoesNotContain(offeredTools, t => t.IsMutation);
        Assert.DoesNotContain(offeredTools, t => t.Name == InventoryToolNames.RecordReceipt);
        Assert.Equal(0, adapter.RecordReceiptCalls);

        var staged = Assert.Single(staging.StageCalls).PlainText;
        Assert.False(string.IsNullOrWhiteSpace(staged));
        Assert.DoesNotContain("записано", staged, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("добавлено", staged, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_disables_both_read_groups_when_inventoryGroupEnabled_is_false()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        InventoryDomainDiscoveryRequest? captured = null;

        var discovery = new ScriptedDiscoveryModel(req =>
        {
            captured = req;
            return new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "Доступ к остаткам сейчас отключён.",
                Usage: new InventoryTokenUsage(15, 10, InventoryTokenUsageKind.Actual)
            );
        });

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            discovery,
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected turn")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: false
            )
        );
        Assert.NotNull(captured);
        Assert.Empty(captured.AvailableDomains);
    }

    [Theory]
    [InlineData("/status")]
    [InlineData("  /status")]
    [InlineData("\t/stock")]
    [InlineData("\n/timers")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello\0world")]
    public async Task TryProcessAndStageAsync_rejects_slash_prefixed_blank_or_nul_text_before_spending(
        string text
    )
    {
        var events = new List<string>();
        var bound = CreateBoundMessage(text);
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var discoveryCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new InvalidOperationException("Must not spend.");
            }),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Must not spend.")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(0, discoveryCalls);
        Assert.Empty(quota.Reserves);
        Assert.Empty(staging.StageCalls);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("correlation-mismatch")]
    [InlineData("owner-mismatch")]
    [InlineData("zero-message-id")]
    [InlineData("zero-sender-id")]
    [InlineData("chat-mismatch")]
    [InlineData("wrong-bot-key")]
    public async Task TryProcessAndStageAsync_rejects_invalid_initial_bound_message_before_spending(
        string caseName
    )
    {
        var initial = caseName switch
        {
            "null" => null,
            "correlation-mismatch" => CreateBoundMessage("hello", correlationId: otherInboxId),
            "owner-mismatch" => CreateBoundMessage("hello", ownerId: userB),
            "zero-message-id" => CreateBoundMessage("hello", messageId: 0L),
            "zero-sender-id" => CreateBoundMessage("hello", senderId: 0L, chatId: 0L),
            "chat-mismatch" => CreateBoundMessage(
                "hello",
                senderId: senderUserId,
                chatId: otherSenderUserId
            ),
            "wrong-bot-key" => CreateBoundMessage("hello", verifiedBotKey: otherBotKey),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName)),
        };

        var events = new List<string>();
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var discoveryCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, initial),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new InvalidOperationException("Must not spend.");
            }),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Must not spend.")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(0, discoveryCalls);
        Assert.Empty(quota.Reserves);
        Assert.Empty(staging.StageCalls);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("text-changed")]
    [InlineData("message-id-changed")]
    [InlineData("sender-changed")]
    [InlineData("chat-changed")]
    [InlineData("owner-changed")]
    [InlineData("correlation-changed")]
    [InlineData("bot-key-changed")]
    public async Task TryProcessAndStageAsync_refuses_to_stage_on_stale_or_mismatched_reread(
        string caseName
    )
    {
        var initial = CreateBoundMessage("Сколько солода?");
        var rechecked = caseName switch
        {
            "null" => null,
            "text-changed" => CreateBoundMessage("Сколько солода? "),
            "message-id-changed" => CreateBoundMessage(
                "Сколько солода?",
                messageId: otherTelegramMessageId
            ),
            "sender-changed" => CreateBoundMessage(
                "Сколько солода?",
                senderId: otherSenderUserId,
                chatId: senderUserId
            ),
            "chat-changed" => CreateBoundMessage(
                "Сколько солода?",
                senderId: senderUserId,
                chatId: otherSenderUserId
            ),
            "owner-changed" => CreateBoundMessage("Сколько солода?", ownerId: userB),
            "correlation-changed" => CreateBoundMessage(
                "Сколько солода?",
                correlationId: otherInboxId
            ),
            "bot-key-changed" => CreateBoundMessage("Сколько солода?", verifiedBotKey: otherBotKey),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName)),
        };

        var events = new List<string>();
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, initial, rechecked),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "На складе 5 кг.",
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected turn")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Empty(staging.StageCalls);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_returns_false_when_staging_store_refuses()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: false);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "На складе 5 кг.",
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected turn")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Single(staging.StageCalls);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_stages_deterministic_token_budget_reply_when_quota_exhausted_before_first_step()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay, denyExhausted: true);
        var discoveryCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new InvalidOperationException("Must not invoke provider.");
            }),
            new ScriptedTurnModel(
                (_, _) => throw new InvalidOperationException("Must not invoke.")
            ),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(0, discoveryCalls);
        Assert.Single(quota.Reserves);
        var text = Assert.Single(staging.StageCalls).PlainText;
        Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(text));
        Assert.Contains("лимит токенов", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("суточн", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("дневн", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_handles_provider_outage_without_retry_or_leaking_secrets()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var discoveryCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new HttpRequestException($"Provider failed with {secretText}");
            }),
            new ScriptedTurnModel(
                (_, _) => throw new InvalidOperationException("Must not invoke.")
            ),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(1, discoveryCalls);
        var text = Assert.Single(staging.StageCalls).PlainText;
        Assert.DoesNotContain(secretText, text, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpRequestException", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_does_not_fallback_to_non_metered_handler_when_quota_store_missing()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var discoveryCalls = 0;

        var services = new ServiceCollection();
        services.AddScoped<TelegramSlashReadActorContext>();
        services.AddScoped<IApplicationActorContext>(sp =>
            sp.GetRequiredService<TelegramSlashReadActorContext>()
        );
        services.AddScoped<ITelegramInboxClaimRepository>(_ => new ScriptedClaimRepo(
            CreateClaimFence(),
            events
        ));
        services.AddScoped<ITelegramInboxBindRepository>(_ => new ScriptedBindRepo(
            CreateBindReceipt(),
            events
        ));
        services.AddScoped<ITelegramConversationAppendRepository>(_ => new ScriptedAppendRepo(
            CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
            events
        ));
        services.AddScoped<ITelegramInboxBoundReader>(_ => new ScriptedBoundReader(
            events,
            bound,
            bound
        ));
        services.AddScoped<ITelegramSlashReplyStagingStore>(_ => staging);
        services.AddScoped<IInventoryToolBinder, InventoryToolBinder>();
        services.AddScoped<IInventoryToolAdapter>(_ => new RecordingInventoryToolAdapter(
            events,
            CreateDetailedPage()
        ));
        services.AddScoped<ICanonicalIngredientQueries>(_ => new RecordingCanonicalQueries(events));
        services.AddScoped<IInventoryDomainDiscoveryModel>(_ => new ScriptedDiscoveryModel(_ =>
        {
            discoveryCalls++;
            throw new InvalidOperationException("Must not call model without meter.");
        }));
        services.AddScoped<IInventoryTextTurnModel>(_ => new ScriptedTurnModel(
            (_, _) => throw new InvalidOperationException("Must not call.")
        ));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(0, discoveryCalls);
        var missingMeterText = Assert.Single(staging.StageCalls).PlainText;
        Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(missingMeterText));
        Assert.Contains("Не удалось обработать запрос", missingMeterText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null-claim")]
    [InlineData("wrong-claim-inbox")]
    [InlineData("null-bind")]
    [InlineData("non-incremented-bind-version")]
    [InlineData("unknown-append-disposition")]
    public async Task TryProcessAndStageAsync_rejects_stale_claim_bind_or_append_before_bound_read_or_spending(
        string caseName
    )
    {
        var events = new List<string>();
        var claimFence = caseName switch
        {
            "null-claim" => null,
            "wrong-claim-inbox" => new TelegramInboxLeaseFence(
                otherInboxId,
                leaseToken,
                2L,
                leaseUntil
            ),
            _ => CreateClaimFence(),
        };
        var bindReceipt = caseName switch
        {
            "null-bind" => null,
            "non-incremented-bind-version" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(inboxId, leaseToken, 2L, leaseUntil),
                userA,
                identityA
            ),
            _ => CreateBindReceipt(),
        };
        var appendReceipt = caseName switch
        {
            "unknown-append-disposition" => new TelegramConversationAppendReceipt(
                messageId,
                conversationId,
                (TelegramConversationAppendDisposition)99
            ),
            _ => CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
        };

        var bound = CreateBoundMessage("Сколько солода?");
        var reader = new ScriptedBoundReader(events, bound, bound);
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var discoveryCalls = 0;

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(claimFence, events),
            new ScriptedBindRepo(bindReceipt, events),
            new ScriptedAppendRepo(appendReceipt, events),
            reader,
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ =>
            {
                discoveryCalls++;
                throw new InvalidOperationException("Must not spend.");
            }),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Must not spend.")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.False(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        Assert.Equal(0, reader.Calls);
        Assert.Equal(0, discoveryCalls);
        Assert.Empty(quota.Reserves);
        Assert.Empty(staging.StageCalls);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_stages_deterministic_replies_for_iteration_limit_and_canonical_clarification()
    {
        var bound = CreateBoundMessage("Сколько пилснера?");

        // 1. Iteration limit exceeded (maxModelSteps = 1, discovery consumes the only step).
        var iterEvents = new List<string>();
        var iterStaging = new ScriptedStagingStore(iterEvents, stageResult: true);
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedClaimRepo(CreateClaimFence(), iterEvents),
                new ScriptedBindRepo(CreateBindReceipt(), iterEvents),
                new ScriptedAppendRepo(
                    CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                    iterEvents
                ),
                new ScriptedBoundReader(iterEvents, bound, bound),
                iterStaging,
                new ScriptedQuotaStore(iterEvents, dailyUsageDay: usageDay),
                new RecordingInventoryToolAdapter(iterEvents, CreateDetailedPage()),
                new RecordingCanonicalQueries(iterEvents),
                new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                    SelectedDomain: inventoryGroupName,
                    FinalText: null,
                    Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                )),
                new ScriptedTurnModel(
                    (_, _) => throw new InvalidOperationException("Should stop at step limit.")
                ),
                events: iterEvents
            )
        )
        {
            var processor = new TelegramPrivateOrdinaryTextProcessor(
                provider.GetRequiredService<IServiceScopeFactory>(),
                new TelegramOrdinaryTextBudgets(1, 2, 500, 1000)
            );
            Assert.True(
                await processor.TryProcessAndStageAsync(botKey, inboxId, leaseDuration, true)
            );
            var text = Assert.Single(iterStaging.StageCalls).PlainText;
            Assert.Contains("лимит шагов", text, StringComparison.OrdinalIgnoreCase);
        }

        // 2. Canonical search NoMatch -> ClarificationRequired deterministic reply.
        var clarEvents = new List<string>();
        var clarStaging = new ScriptedStagingStore(clarEvents, stageResult: true);
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedClaimRepo(CreateClaimFence(), clarEvents),
                new ScriptedBindRepo(CreateBindReceipt(), clarEvents),
                new ScriptedAppendRepo(
                    CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                    clarEvents
                ),
                new ScriptedBoundReader(clarEvents, bound, bound),
                clarStaging,
                new ScriptedQuotaStore(clarEvents, dailyUsageDay: usageDay),
                new RecordingInventoryToolAdapter(clarEvents, CreateDetailedPage()),
                new RecordingCanonicalQueries(clarEvents),
                new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                    SelectedDomain: canonicalGroupName,
                    FinalText: null,
                    Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                )),
                new ScriptedTurnModel(
                    (_, _) =>
                        new InventoryTurnModelStepResult(
                            Proposal: new InventoryToolCallProposal(
                                "canon-1",
                                InventoryToolNames.CanonicalSearchIngredients,
                                """{"text":"неизвестный солод"}"""
                            ),
                            FinalText: null,
                            Usage: new InventoryTokenUsage(25, 10, InventoryTokenUsageKind.Actual)
                        )
                ),
                events: clarEvents
            )
        )
        {
            var processor = new TelegramPrivateOrdinaryTextProcessor(
                provider.GetRequiredService<IServiceScopeFactory>(),
                defaultBudgets
            );
            Assert.True(
                await processor.TryProcessAndStageAsync(botKey, inboxId, leaseDuration, true)
            );
            var text = Assert.Single(clarStaging.StageCalls).PlainText;
            Assert.Contains("уточнение", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task TryProcessAndStageAsync_handles_application_read_failure_without_leaking_error_details()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);
        var adapter = new RecordingInventoryToolAdapter(
            events,
            QueryResult<InventoryDetailedPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, secretText)
            )
        );

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            adapter,
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: inventoryGroupName,
                FinalText: null,
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel(
                (_, _) =>
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            "call-1",
                            InventoryToolNames.GetDetailed,
                            """{"offset":0,"limit":50}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(30, 10, InventoryTokenUsageKind.Actual)
                    )
            ),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        Assert.True(
            await processor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                inventoryGroupEnabled: true
            )
        );
        var text = Assert.Single(staging.StageCalls).PlainText;
        Assert.DoesNotContain(secretText, text, StringComparison.Ordinal);
        Assert.Contains("недоступны", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TryProcessAndStageAsync_validates_arguments_and_observes_cancellation_before_staging()
    {
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        var quota = new ScriptedQuotaStore(events, dailyUsageDay: usageDay);

        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            quota,
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "На складе 5 кг.",
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            processor.TryProcessAndStageAsync(botKey, Guid.Empty, leaseDuration, true)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            processor.TryProcessAndStageAsync(botKey, inboxId, TimeSpan.Zero, true)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            processor.TryProcessAndStageAsync(" bad ", inboxId, leaseDuration, true)
        );
        Assert.Empty(events);

        using (var preCanceled = new CancellationTokenSource())
        {
            preCanceled.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                processor.TryProcessAndStageAsync(
                    botKey,
                    inboxId,
                    leaseDuration,
                    true,
                    preCanceled.Token
                )
            );
            Assert.Empty(events);
        }

        using var midRunCts = new CancellationTokenSource();
        var midCancelEvents = new List<string>();
        var midCancelStaging = new ScriptedStagingStore(midCancelEvents, stageResult: true);
        await using var midCancelProvider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), midCancelEvents),
            new ScriptedBindRepo(CreateBindReceipt(), midCancelEvents),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                midCancelEvents
            ),
            new ScriptedBoundReader(
                midCancelEvents,
                bound,
                bound,
                onCall: index =>
                {
                    if (index == 1)
                    {
                        midRunCts.Cancel();
                    }
                }
            ),
            midCancelStaging,
            new ScriptedQuotaStore(midCancelEvents, dailyUsageDay: usageDay),
            new RecordingInventoryToolAdapter(midCancelEvents, CreateDetailedPage()),
            new RecordingCanonicalQueries(midCancelEvents),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: "На складе 5 кг.",
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected")),
            events: midCancelEvents
        );

        var midCancelProcessor = new TelegramPrivateOrdinaryTextProcessor(
            midCancelProvider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            midCancelProcessor.TryProcessAndStageAsync(
                botKey,
                inboxId,
                leaseDuration,
                true,
                midRunCts.Token
            )
        );
        Assert.Empty(midCancelStaging.StageCalls);
    }

    [Fact]
    public async Task Formatter_sanitizes_output_and_rejects_malformed_blank_oversized_and_impossible_outcomes()
    {
        var bidiReply = "Пилснер\u202E: 5\u2066 кг\u2069\nХмель\u200F: 100 г";
        var formattedBidi = TelegramOrdinaryTextReplyFormatter.TryFormat(
            inboxId,
            CreateResult(InventoryTurnOutcome.TextReply, replyText: bidiReply)
        );
        Assert.Equal("Пилснер: 5 кг\nХмель: 100 г", formattedBidi);
        Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(formattedBidi));

        var invalidTextCases = new[]
        {
            null,
            "",
            "   ",
            "bad\0text",
            "bad\uD800surrogate",
            "bad\uDC00surrogate",
            "\u202E\u2066\u2069",
            new string('а', TelegramSlashReplyFormatter.MaxMessageUtf16Length + 1),
        };
        foreach (var bad in invalidTextCases)
        {
            var fallback = TelegramOrdinaryTextReplyFormatter.TryFormat(
                inboxId,
                CreateResult(InventoryTurnOutcome.TextReply, replyText: bad)
            );
            Assert.NotNull(fallback);
            Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(fallback));
            Assert.DoesNotContain("\uD800", fallback, StringComparison.Ordinal);
            Assert.DoesNotContain("\uDC00", fallback, StringComparison.Ordinal);
            Assert.DoesNotContain("\0", fallback, StringComparison.Ordinal);
            Assert.DoesNotContain("\u202E", fallback, StringComparison.Ordinal);
        }

        var deterministicOutcomes = new[]
        {
            InventoryTurnOutcome.ModelFailed,
            InventoryTurnOutcome.TokenBudgetExhausted,
            InventoryTurnOutcome.IterationLimitExceeded,
            InventoryTurnOutcome.ProposalRejected,
            InventoryTurnOutcome.ClarificationRequired,
            InventoryTurnOutcome.ApplicationFailed,
        };
        foreach (var outcome in deterministicOutcomes)
        {
            var formatted = TelegramOrdinaryTextReplyFormatter.TryFormat(
                inboxId,
                CreateResult(outcome, replyText: secretText)
            );
            Assert.NotNull(formatted);
            Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(formatted));
            Assert.DoesNotContain(secretText, formatted, StringComparison.Ordinal);
        }

        var rejectedOutcomes = new[]
        {
            InventoryTurnOutcome.ReceiptCommitted,
            InventoryTurnOutcome.StockDetailed,
            InventoryTurnOutcome.AuthenticationRequired,
            InventoryTurnOutcome.PermissionDenied,
            InventoryTurnOutcome.UnsupportedUpdateKind,
            InventoryTurnOutcome.UnsupportedCommand,
            InventoryTurnOutcome.InvalidRequest,
            (InventoryTurnOutcome)999,
        };
        foreach (var outcome in rejectedOutcomes)
        {
            Assert.Null(
                TelegramOrdinaryTextReplyFormatter.TryFormat(
                    inboxId,
                    CreateResult(outcome, replyText: "should never stage")
                )
            );
        }

        Assert.Null(
            TelegramOrdinaryTextReplyFormatter.TryFormat(
                inboxId,
                CreateResult(
                    InventoryTurnOutcome.TextReply,
                    replyText: "ok",
                    correlationId: otherInboxId
                )
            )
        );
        Assert.Null(
            TelegramOrdinaryTextReplyFormatter.TryFormat(
                inboxId,
                CreateResult(
                    InventoryTurnOutcome.TextReply,
                    replyText: "ok",
                    committedReceipt: new RecordInventoryReceiptResult(
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        1m,
                        "kg",
                        leaseUntil,
                        false
                    )
                )
            )
        );
        Assert.Null(
            TelegramOrdinaryTextReplyFormatter.TryFormat(
                Guid.Empty,
                CreateResult(InventoryTurnOutcome.TextReply, "ok")
            )
        );
        Assert.Null(TelegramOrdinaryTextReplyFormatter.TryFormat(inboxId, null));

        // Also confirm malformed model output stages the safe Russian fallback end-to-end.
        var events = new List<string>();
        var bound = CreateBoundMessage("Сколько солода?");
        var staging = new ScriptedStagingStore(events, stageResult: true);
        await using var provider = BuildOfflineProvider(
            new ScriptedClaimRepo(CreateClaimFence(), events),
            new ScriptedBindRepo(CreateBindReceipt(), events),
            new ScriptedAppendRepo(
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                events
            ),
            new ScriptedBoundReader(events, bound, bound),
            staging,
            new ScriptedQuotaStore(events, dailyUsageDay: usageDay),
            new RecordingInventoryToolAdapter(events, CreateDetailedPage()),
            new RecordingCanonicalQueries(events),
            new ScriptedDiscoveryModel(_ => new InventoryDomainDiscoveryResult(
                SelectedDomain: null,
                FinalText: new string('я', TelegramSlashReplyFormatter.MaxMessageUtf16Length + 10),
                Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
            )),
            new ScriptedTurnModel((_, _) => throw new InvalidOperationException("Unexpected")),
            events: events
        );

        var processor = new TelegramPrivateOrdinaryTextProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            defaultBudgets
        );
        Assert.True(await processor.TryProcessAndStageAsync(botKey, inboxId, leaseDuration, true));
        var stagedFallback = Assert.Single(staging.StageCalls).PlainText;
        Assert.True(TelegramPlainTextSendRequest.IsValidPlainText(stagedFallback));
    }

    private static ServiceProvider BuildOfflineProvider(
        ITelegramInboxClaimRepository claim,
        ITelegramInboxBindRepository bind,
        ITelegramConversationAppendRepository append,
        ITelegramInboxBoundReader reader,
        ITelegramSlashReplyStagingStore staging,
        IAiQuotaReservationStore quota,
        IInventoryToolAdapter adapter,
        ICanonicalIngredientQueries canonical,
        IInventoryDomainDiscoveryModel discovery,
        IInventoryTextTurnModel turnModel,
        Action<IApplicationActorContext>? onAdapterResolved = null,
        List<string>? events = null
    )
    {
        var services = new ServiceCollection();
        services.AddScoped<TelegramSlashReadActorContext>();
        services.AddScoped<IApplicationActorContext>(sp =>
            sp.GetRequiredService<TelegramSlashReadActorContext>()
        );
        services.AddScoped(_ => claim);
        services.AddScoped(_ => bind);
        services.AddScoped(_ => append);
        services.AddScoped(_ => reader);
        services.AddScoped(_ => staging);
        services.AddScoped(_ => quota);
        services.AddScoped<IInventoryToolBinder, InventoryToolBinder>();
        services.AddScoped<IInventoryToolAdapter>(sp =>
        {
            onAdapterResolved?.Invoke(sp.GetRequiredService<IApplicationActorContext>());
            return adapter;
        });
        services.AddScoped(_ => canonical);
        services.AddScoped(_ => discovery);
        services.AddScoped(_ => turnModel);
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static TelegramInboxLeaseFence CreateClaimFence() =>
        new(inboxId, leaseToken, 2L, leaseUntil);

    private static TelegramInboxBindReceipt CreateBindReceipt() =>
        new(new TelegramInboxLeaseFence(inboxId, leaseToken, 3L, leaseUntil), userA, identityA);

    private static TelegramConversationAppendReceipt CreateAppendReceipt(
        TelegramConversationAppendDisposition disposition
    ) => new(messageId, conversationId, disposition);

    private static TelegramInboxBoundMessage CreateBoundMessage(
        string? text,
        Guid? correlationId = null,
        long? senderId = null,
        long? chatId = null,
        Guid? ownerId = null,
        long? messageId = null,
        string? verifiedBotKey = null
    ) =>
        new(
            new TelegramSlashMessage(
                correlationId ?? inboxId,
                senderId ?? senderUserId,
                chatId ?? senderId ?? senderUserId,
                ownerId ?? userA,
                text
            )
            {
                VerifiedBotKey = verifiedBotKey,
            },
            messageId ?? telegramMessageId
        );

    private static InventoryDetailedPage CreateDetailedPage() =>
        new(
            Items:
            [
                new InventoryIngredientBalance(
                    new IngredientIdentity("Malt", ingredientId),
                    Guid.NewGuid(),
                    "Pilsner",
                    "kg",
                    5m,
                    1L
                ),
            ],
            Query: new InventoryDetailedQuery(),
            TotalRows: 1,
            HasMore: false
        );

    private static InventoryTextTurnResult CreateResult(
        InventoryTurnOutcome outcome,
        string? replyText = null,
        Guid? correlationId = null,
        RecordInventoryReceiptResult? committedReceipt = null
    ) =>
        new(
            Outcome: outcome,
            CorrelationId: correlationId ?? inboxId,
            ReplyText: replyText,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: committedReceipt,
            QueryError: null,
            CommandError: null,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: []
        );

    private sealed class ScriptedClaimRepo(TelegramInboxLeaseFence? fence, List<string> events)
        : ITelegramInboxClaimRepository
    {
        public List<Guid> DistinctScopeIds { get; } = [];

        public Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add("claim");
            return Task.FromResult(fence);
        }
    }

    private sealed class ScriptedBindRepo(TelegramInboxBindReceipt? receipt, List<string> events)
        : ITelegramInboxBindRepository
    {
        public List<Guid> DistinctScopeIds { get; } = [];

        public Task<TelegramInboxBindReceipt?> TryBindAsync(
            string botKey,
            TelegramInboxLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add("bind");
            return Task.FromResult(receipt);
        }
    }

    private sealed class ScriptedAppendRepo(
        TelegramConversationAppendReceipt? receipt,
        List<string> events
    ) : ITelegramConversationAppendRepository
    {
        public List<Guid> DistinctScopeIds { get; } = [];

        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException("Only private append is valid here.");

        public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            CancellationToken cancellationToken = default
        )
        {
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add("append");
            return Task.FromResult(receipt);
        }
    }

    private sealed class ScriptedBoundReader(
        List<string> events,
        params TelegramInboxBoundMessage?[] responses
    ) : ITelegramInboxBoundReader
    {
        private readonly Action<int>? onCall;
        public int Calls { get; private set; }
        public List<Guid> DistinctScopeIds { get; } = [];

        public ScriptedBoundReader(
            List<string> events,
            TelegramInboxBoundMessage? first,
            TelegramInboxBoundMessage? second,
            Action<int>? onCall
        )
            : this(events, first, second)
        {
            this.onCall = onCall;
        }

        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            var index = this.Calls++;
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add($"bound-read:{index}");
            this.onCall?.Invoke(index);
            return Task.FromResult(index < responses.Length ? responses[index] : null);
        }
    }

    private sealed class ScriptedStagingStore(
        List<string> events,
        bool stageResult = false,
        bool duplicateResult = false
    ) : ITelegramSlashReplyStagingStore
    {
        public List<Guid> DistinctScopeIds { get; } = [];
        public List<(
            string BotKey,
            TelegramInboxBindReceipt BindReceipt,
            TelegramConversationAppendReceipt AppendReceipt,
            string PlainText
        )> StageCalls { get; } = [];
        public List<(
            string BotKey,
            TelegramInboxBindReceipt BindReceipt,
            TelegramConversationAppendReceipt AppendReceipt
        )> DuplicateCalls { get; } = [];

        public Task<bool> TryStageAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            string plainText,
            CancellationToken cancellationToken = default
        )
        {
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add("stage");
            this.StageCalls.Add((botKey, bindReceipt, appendReceipt, plainText));
            return Task.FromResult(stageResult);
        }

        public Task<bool> TryCompleteDuplicateAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            CancellationToken cancellationToken = default
        )
        {
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add("complete-duplicate");
            this.DuplicateCalls.Add((botKey, bindReceipt, appendReceipt));
            return Task.FromResult(duplicateResult);
        }
    }

    private sealed class ScriptedQuotaStore(
        List<string> events,
        DateOnly dailyUsageDay,
        bool denyExhausted = false
    ) : IAiQuotaReservationStore
    {
        public List<Guid> DistinctScopeIds { get; } = [];
        public List<(
            Guid OwnerId,
            Guid AttemptId,
            Guid CorrelationId,
            AiQuotaResource Resource,
            int RequestedUnits,
            int DailyLimit
        )> Reserves { get; } = [];
        public List<(Guid OwnerId, Guid AttemptId, long ChargedUnits)> Settlements { get; } = [];

        public Task<AiQuotaReservationResult> ReserveAsync(
            Guid ownerId,
            Guid attemptId,
            Guid correlationId,
            AiQuotaResource resource,
            int requestedUnits,
            int dailyLimit,
            CancellationToken cancellationToken = default
        )
        {
            var index = this.Reserves.Count;
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add($"quota-reserve:{index}");
            this.Reserves.Add(
                (ownerId, attemptId, correlationId, resource, requestedUnits, dailyLimit)
            );
            return Task.FromResult(
                denyExhausted
                    ? AiQuotaReservationResult.DeniedExhausted(dailyUsageDay)
                    : AiQuotaReservationResult.Granted(
                        Math.Min(requestedUnits, dailyLimit),
                        dailyUsageDay
                    )
            );
        }

        public Task<AiQuotaSettlementResult> SettleAsync(
            Guid ownerId,
            Guid attemptId,
            long chargedUnits,
            CancellationToken cancellationToken = default
        )
        {
            var index = this.Settlements.Count;
            this.DistinctScopeIds.Add(Guid.NewGuid());
            events.Add($"quota-settle:{index}");
            this.Settlements.Add((ownerId, attemptId, chargedUnits));
            return Task.FromResult(AiQuotaSettlementResult.Settled(chargedUnits, dailyUsageDay));
        }
    }

    private sealed class RecordingInventoryToolAdapter : IInventoryToolAdapter
    {
        private readonly List<string> events;
        private readonly QueryResult<InventoryDetailedPage> detailedResult;

        public RecordingInventoryToolAdapter(List<string> events, InventoryDetailedPage page)
            : this(events, QueryResult<InventoryDetailedPage>.Success(page)) { }

        public RecordingInventoryToolAdapter(
            List<string> events,
            QueryResult<InventoryDetailedPage> detailedResult
        )
        {
            this.events = events;
            this.detailedResult = detailedResult;
        }

        public int GetDetailedCalls { get; private set; }
        public int ListHistoryCalls { get; private set; }
        public int RecordReceiptCalls { get; private set; }

        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.GetDetailedCalls++;
            this.events.Add("tool-get-detailed");
            return Task.FromResult(this.detailedResult);
        }

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.ListHistoryCalls++;
            this.events.Add("tool-list-history");
            throw new NotSupportedException("Unexpected history call.");
        }

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        )
        {
            this.RecordReceiptCalls++;
            this.events.Add("tool-record-receipt");
            throw new NotSupportedException("Write must never be called.");
        }
    }

    private sealed class RecordingCanonicalQueries(List<string> events)
        : ICanonicalIngredientQueries
    {
        public Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("tool-canonical-search");
            return Task.FromResult(
                QueryResult<CanonicalIngredientSearchPage>.Success(
                    new CanonicalIngredientSearchPage(
                        [],
                        query,
                        0,
                        false,
                        CanonicalIngredientMatchStatus.NoMatch
                    )
                )
            );
        }
    }

    private sealed class ScriptedDiscoveryModel(
        Func<InventoryDomainDiscoveryRequest, InventoryDomainDiscoveryResult> handler
    ) : IInventoryDomainDiscoveryModel
    {
        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(handler(request));
    }

    private sealed class ScriptedTurnModel(
        Func<InventoryTurnModelRequest, int, InventoryTurnModelStepResult> handler
    ) : IInventoryTextTurnModel
    {
        private int calls;

        public Task<InventoryTurnModelStepResult> StepAsync(
            InventoryTurnModelRequest request,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(handler(request, this.calls++));
    }
}
