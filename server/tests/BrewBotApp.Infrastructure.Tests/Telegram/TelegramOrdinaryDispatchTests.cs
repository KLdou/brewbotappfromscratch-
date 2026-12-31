using System.Reflection;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramOrdinaryDispatchTests
{
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_ordinary_dispatch_test;Username=unused";
    private const string validBotToken = "424242:synthetic_ordinary_token-01";
    private const string rotatedBotToken = "424242:synthetic_ordinary_rotated-02";
    private const string validWebhookSecret = "Wh_Ordinary_Secret-01_Az9";
    private const string expectedBotKey = "telegram:424242";
    private const string secretExceptionText = "SECRET_MODEL_OR_DB_TOKEN_ABC_999";
    private const long senderTelegramUserId = 880001L;
    private const long telegramMessageId = 990101L;

    private static readonly Guid ownerUserId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    private static readonly Guid identityId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid conversationId = Guid.Parse(
        "33333333-3333-3333-3333-333333333301"
    );
    private static readonly Guid messageId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 4, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly usageDay = new(2026, 12, 31);
    private static readonly TelegramOrdinaryTextSettings defaultSettings = new(
        maxModelSteps: 4,
        maxToolCalls: 2,
        turnTokenBudget: 1000,
        dailyTokenLimit: 2500
    );

    [Fact]
    public void Public_surface_is_minimal_and_settings_and_runtime_redact_secrets()
    {
        Assert.True(typeof(ITelegramOrdinaryTextRuntime).IsPublic);
        Assert.True(typeof(TelegramOrdinaryTextSettings).IsPublic);
        Assert.False(typeof(ITelegramOrdinaryTextCandidateReader).IsPublic);
        Assert.False(typeof(TelegramOrdinaryTextRuntime).IsPublic);

        var runtimeMembers = typeof(ITelegramOrdinaryTextRuntime)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["DispatchOnceAsync"], runtimeMembers);

        var readerMembers = typeof(ITelegramOrdinaryTextCandidateReader)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["ReadOrdinaryInboxCandidatesAsync"], readerMembers);

        var settingsProps = typeof(TelegramOrdinaryTextSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            ["DailyTokenLimit", "MaxModelSteps", "MaxToolCalls", "TurnTokenBudget"],
            settingsProps
        );

        var settingsText = TelegramOrdinaryDispatchTests.defaultSettings.ToString();
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validBotToken, settingsText);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validWebhookSecret, settingsText);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.expectedBotKey, settingsText);

        using var emptyProvider = new ServiceCollection().BuildServiceProvider();
        var processor = new TelegramPrivateOrdinaryTextProcessor(
            emptyProvider.GetRequiredService<IServiceScopeFactory>(),
            new TelegramOrdinaryTextBudgets(4, 2, 1000, 2500)
        );
        var runtime = new TelegramOrdinaryTextRuntime(
            TelegramOrdinaryDispatchTests.expectedBotKey,
            emptyProvider.GetRequiredService<IServiceScopeFactory>(),
            processor,
            new FixedClock(TelegramOrdinaryDispatchTests.baseUtc)
        );
        var runtimeText = runtime.ToString() ?? string.Empty;
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.expectedBotKey, runtimeText);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validBotToken, runtimeText);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validWebhookSecret, runtimeText);
    }

    [Theory]
    [InlineData(0, 2, 100, 200)]
    [InlineData(-1, 2, 100, 200)]
    [InlineData(2, 0, 100, 200)]
    [InlineData(2, -1, 100, 200)]
    [InlineData(2, 2, 0, 200)]
    [InlineData(2, 2, -5, 200)]
    [InlineData(2, 2, 100, 0)]
    [InlineData(2, 2, 100, -10)]
    public void Settings_reject_nonpositive_budgets(
        int maxModelSteps,
        int maxToolCalls,
        int turnTokenBudget,
        int dailyTokenLimit
    )
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramOrdinaryTextSettings(
                maxModelSteps,
                maxToolCalls,
                turnTokenBudget,
                dailyTokenLimit
            )
        );
    }

    [Fact]
    public async Task Di_graphs_keep_ordinary_runtime_opt_in_and_validate_scopes_without_eager_provider_calls()
    {
        var baseServices = new ServiceCollection();
        baseServices.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        baseServices.AddBrewBotApplication();
        Assert.DoesNotContain(
            baseServices,
            d => d.ServiceType == typeof(ITelegramOrdinaryTextRuntime)
        );
        Assert.DoesNotContain(
            baseServices,
            d => d.ServiceType == typeof(ITelegramOrdinaryTextCandidateReader)
        );
        Assert.DoesNotContain(baseServices, d => d.ServiceType == typeof(IAiQuotaReservationStore));

        var optOutServices = new ServiceCollection();
        optOutServices.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        optOutServices.AddBrewBotApplication();
        optOutServices.AddTelegramRuntime(
            TelegramOrdinaryDispatchTests.validBotToken,
            TelegramOrdinaryDispatchTests.validWebhookSecret
        );
        Assert.Contains(optOutServices, d => d.ServiceType == typeof(ITelegramRuntime));
        Assert.DoesNotContain(
            optOutServices,
            d => d.ServiceType == typeof(ITelegramOrdinaryTextRuntime)
        );
        Assert.DoesNotContain(
            optOutServices,
            d => d.ServiceType == typeof(ITelegramOrdinaryTextCandidateReader)
        );
        Assert.DoesNotContain(
            optOutServices,
            d => d.ServiceType == typeof(TelegramPrivateOrdinaryTextProcessor)
        );
        Assert.DoesNotContain(
            optOutServices,
            d => d.ServiceType == typeof(IAiQuotaReservationStore)
        );

        var modelFactoryCalls = 0;
        var discoveryFactoryCalls = 0;
        var optInServices = new ServiceCollection();
        optInServices.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        optInServices.AddBrewBotApplication();
        optInServices.AddSingleton<IInventoryTextTurnModel>(_ =>
        {
            modelFactoryCalls++;
            return new ScriptedTurnModel(
                (_, _, _) => throw new InvalidOperationException("unused")
            );
        });
        optInServices.AddSingleton<IInventoryDomainDiscoveryModel>(_ =>
        {
            discoveryFactoryCalls++;
            return new ScriptedDiscoveryModel(_ => throw new InvalidOperationException("unused"));
        });
        optInServices.AddTelegramRuntime(
            TelegramOrdinaryDispatchTests.validBotToken,
            TelegramOrdinaryDispatchTests.validWebhookSecret,
            TelegramOrdinaryDispatchTests.defaultSettings
        );

        Assert.DoesNotContain(
            optInServices,
            d =>
                d.ServiceType.FullName?.Contains("IHostedService", StringComparison.Ordinal) == true
        );
        Assert.Contains(
            optInServices,
            d =>
                d.ServiceType == typeof(ITelegramOrdinaryTextCandidateReader)
                && d.Lifetime == ServiceLifetime.Scoped
        );
        Assert.Contains(
            optInServices,
            d =>
                d.ServiceType == typeof(IAiQuotaReservationStore)
                && d.Lifetime == ServiceLifetime.Scoped
        );
        Assert.Equal(0, modelFactoryCalls);
        Assert.Equal(0, discoveryFactoryCalls);

        await using var provider = optInServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var slashRuntime = provider.GetRequiredService<ITelegramRuntime>();
        var ordinary1 = provider.GetRequiredService<ITelegramOrdinaryTextRuntime>();
        var ordinary2 = provider.GetRequiredService<ITelegramOrdinaryTextRuntime>();
        Assert.IsType<TelegramRuntime>(slashRuntime);
        Assert.IsType<TelegramOrdinaryTextRuntime>(ordinary1);
        Assert.Same(ordinary1, ordinary2);
        Assert.Equal(0, modelFactoryCalls);
        Assert.Equal(0, discoveryFactoryCalls);

        await using var scope = provider.CreateAsyncScope();
        Assert.IsType<TelegramDispatchCandidateReader>(
            scope.ServiceProvider.GetRequiredService<ITelegramOrdinaryTextCandidateReader>()
        );
        Assert.IsType<AiQuotaReservationStore>(
            scope.ServiceProvider.GetRequiredService<IAiQuotaReservationStore>()
        );
        Assert.IsType<TelegramSlashReadActorContext>(
            scope.ServiceProvider.GetRequiredService<IApplicationActorContext>()
        );
    }

    [Fact]
    public void AddTelegramRuntime_overload_rejects_misconfiguration_and_conflicts_before_modifying_services()
    {
        Assert.Throws<ArgumentNullException>(() =>
            TelegramRuntimeServiceCollectionExtensions.AddTelegramRuntime(
                null!,
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );

        var nullSettings = CreateBaseServicesWithModels();
        var nullCount = nullSettings.Count;
        Assert.Throws<ArgumentNullException>(() =>
            nullSettings.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                null!
            )
        );
        Assert.Equal(nullCount, nullSettings.Count);

        var badToken = CreateBaseServicesWithModels();
        var badTokenCount = badToken.Count;
        var tokenEx = Assert.Throws<ArgumentException>(() =>
            badToken.AddTelegramRuntime(
                "bad:token",
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(badTokenCount, badToken.Count);
        Assert.DoesNotContain("bad:token", tokenEx.Message);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validWebhookSecret, tokenEx.Message);

        var badSecret = CreateBaseServicesWithModels();
        var badSecretCount = badSecret.Count;
        var secretEx = Assert.Throws<ArgumentException>(() =>
            badSecret.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                "bad secret",
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(badSecretCount, badSecret.Count);
        Assert.DoesNotContain(TelegramOrdinaryDispatchTests.validBotToken, secretEx.Message);
        Assert.DoesNotContain("bad secret", secretEx.Message);

        // Missing both models.
        var missingBoth = new ServiceCollection();
        missingBoth.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        missingBoth.AddBrewBotApplication();
        var missingBothCount = missingBoth.Count;
        Assert.Throws<InvalidOperationException>(() =>
            missingBoth.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(missingBothCount, missingBoth.Count);

        // Missing turn model.
        var missingTurn = new ServiceCollection();
        missingTurn.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        missingTurn.AddBrewBotApplication();
        missingTurn.AddSingleton<IInventoryDomainDiscoveryModel>(
            new ScriptedDiscoveryModel(_ => throw new InvalidOperationException("unused"))
        );
        var missingTurnCount = missingTurn.Count;
        Assert.Throws<InvalidOperationException>(() =>
            missingTurn.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(missingTurnCount, missingTurn.Count);

        // Missing discovery model.
        var missingDiscovery = new ServiceCollection();
        missingDiscovery.AddBrewBotPersistence(
            TelegramOrdinaryDispatchTests.unusedConnectionString
        );
        missingDiscovery.AddBrewBotApplication();
        missingDiscovery.AddSingleton<IInventoryTextTurnModel>(
            new ScriptedTurnModel((_, _, _) => throw new InvalidOperationException("unused"))
        );
        var missingDiscoveryCount = missingDiscovery.Count;
        Assert.Throws<InvalidOperationException>(() =>
            missingDiscovery.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(missingDiscoveryCount, missingDiscovery.Count);

        // Existing ordinary runtime.
        var existingOrdinary = CreateBaseServicesWithModels();
        existingOrdinary.AddSingleton<ITelegramOrdinaryTextRuntime>(new DummyOrdinaryRuntime());
        var existingOrdinaryCount = existingOrdinary.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingOrdinary.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingOrdinaryCount, existingOrdinary.Count);

        // Existing ordinary candidate reader.
        var existingReader = CreateBaseServicesWithModels();
        existingReader.AddScoped<ITelegramOrdinaryTextCandidateReader>(
            _ => new FakeOrdinaryCandidateReader([])
        );
        var existingReaderCount = existingReader.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingReader.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingReaderCount, existingReader.Count);

        // Existing ordinary processor.
        var existingProcessor = CreateBaseServicesWithModels();
        existingProcessor.AddSingleton(sp => new TelegramPrivateOrdinaryTextProcessor(
            sp.GetRequiredService<IServiceScopeFactory>(),
            new TelegramOrdinaryTextBudgets(4, 2, 1000, 2500)
        ));
        var existingProcessorCount = existingProcessor.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingProcessor.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingProcessorCount, existingProcessor.Count);

        // Existing slash runtime (2-arg then 3-arg).
        var existingSlash = CreateBaseServicesWithModels();
        existingSlash.AddTelegramRuntime(
            TelegramOrdinaryDispatchTests.validBotToken,
            TelegramOrdinaryDispatchTests.validWebhookSecret
        );
        var existingSlashCount = existingSlash.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingSlash.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingSlashCount, existingSlash.Count);

        // Existing actor context.
        var existingActor = CreateBaseServicesWithModels();
        existingActor.AddScoped<IApplicationActorContext, DummyActorContext>();
        var existingActorCount = existingActor.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingActor.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingActorCount, existingActor.Count);

        // Existing sender.
        var existingSender = CreateBaseServicesWithModels();
        existingSender.AddSingleton<ITelegramPlainTextSender>(new SpySender());
        var existingSenderCount = existingSender.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingSender.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );
        Assert.Equal(existingSenderCount, existingSender.Count);
    }

    [Fact]
    public void AddTelegramRuntime_overload_rejects_keyed_only_turn_model_without_modifying_services()
    {
        var keyedTurnOnly = new ServiceCollection();
        keyedTurnOnly.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        keyedTurnOnly.AddBrewBotApplication();
        keyedTurnOnly.AddKeyedSingleton<IInventoryTextTurnModel>(
            "turn",
            new ScriptedTurnModel((_, _, _) => throw new InvalidOperationException("unused"))
        );
        keyedTurnOnly.AddSingleton<IInventoryDomainDiscoveryModel>(
            new ScriptedDiscoveryModel(_ => throw new InvalidOperationException("unused"))
        );
        var keyedTurnBefore = keyedTurnOnly.ToArray();

        var keyedTurnEx = Assert.Throws<InvalidOperationException>(() =>
            keyedTurnOnly.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );

        Assert.Equal(keyedTurnBefore, keyedTurnOnly.ToArray());
        Assert.Contains(
            nameof(IInventoryTextTurnModel),
            keyedTurnEx.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramOrdinaryDispatchTests.validBotToken,
            keyedTurnEx.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramOrdinaryDispatchTests.validWebhookSecret,
            keyedTurnEx.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void AddTelegramRuntime_overload_rejects_keyed_only_discovery_model_without_modifying_services()
    {
        var keyedDiscoveryOnly = new ServiceCollection();
        keyedDiscoveryOnly.AddBrewBotPersistence(
            TelegramOrdinaryDispatchTests.unusedConnectionString
        );
        keyedDiscoveryOnly.AddBrewBotApplication();
        keyedDiscoveryOnly.AddSingleton<IInventoryTextTurnModel>(
            new ScriptedTurnModel((_, _, _) => throw new InvalidOperationException("unused"))
        );
        keyedDiscoveryOnly.AddKeyedSingleton<IInventoryDomainDiscoveryModel>(
            "discovery",
            new ScriptedDiscoveryModel(_ => throw new InvalidOperationException("unused"))
        );
        var keyedDiscoveryBefore = keyedDiscoveryOnly.ToArray();

        var keyedDiscoveryEx = Assert.Throws<InvalidOperationException>(() =>
            keyedDiscoveryOnly.AddTelegramRuntime(
                TelegramOrdinaryDispatchTests.validBotToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            )
        );

        Assert.Equal(keyedDiscoveryBefore, keyedDiscoveryOnly.ToArray());
        Assert.Contains(
            nameof(IInventoryDomainDiscoveryModel),
            keyedDiscoveryEx.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramOrdinaryDispatchTests.validBotToken,
            keyedDiscoveryEx.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            TelegramOrdinaryDispatchTests.validWebhookSecret,
            keyedDiscoveryEx.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task DispatchOnceAsync_stages_one_metered_ordinary_reply_in_isolated_read_scope_without_direct_send()
    {
        var inboxId = Guid.NewGuid();
        var events = new List<string>();
        var candidate = new TelegramDispatchCandidate(
            inboxId,
            inboxId,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-30)
        );
        InventoryDomainDiscoveryRequest? seenDiscovery = null;
        InventoryTurnModelRequest? seenTurn = null;

        await using var harness = new OrdinaryRuntimeHarness(
            events,
            candidates: [candidate],
            inboxId: inboxId,
            text: "Сколько хмеля осталось?",
            botToken: TelegramOrdinaryDispatchTests.rotatedBotToken,
            onDiscovery: req =>
            {
                events.Add("discovery");
                seenDiscovery = req;
                return Task.FromResult(
                    new InventoryDomainDiscoveryResult(
                        SelectedDomain: "inventory",
                        FinalText: null,
                        Usage: new InventoryTokenUsage(40, 10, InventoryTokenUsageKind.Actual)
                    )
                );
            },
            onTurn: (req, _, _) =>
            {
                events.Add("turn-model");
                seenTurn = req;
                return Task.FromResult(
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "На складе 200 г хмеля.",
                        Usage: new InventoryTokenUsage(80, 20, InventoryTokenUsageKind.Actual)
                    )
                );
            }
        );

        var outcome = await harness.OrdinaryRuntime.DispatchOnceAsync();

        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, outcome);
        Assert.Equal(1, harness.OrdinaryReader.Calls);
        Assert.Equal(
            TelegramOrdinaryDispatchTests.expectedBotKey,
            harness.OrdinaryReader.LastBotKey
        );
        Assert.Equal(1, harness.OrdinaryReader.LastLimit);
        Assert.Null(harness.OrdinaryReader.LastAfter);
        Assert.Equal(TelegramOrdinaryDispatchTests.baseUtc, harness.OrdinaryReader.LastNowUtc);
        Assert.Equal(TimeSpan.FromMinutes(2), harness.ClaimRepo.LastLeaseDuration);
        Assert.Equal(TelegramOrdinaryDispatchTests.expectedBotKey, harness.ClaimRepo.LastBotKey);
        Assert.Equal(0, harness.Sender.Calls);

        Assert.NotNull(seenDiscovery);
        Assert.Equal(inboxId, seenDiscovery.CorrelationId);
        Assert.Contains(seenDiscovery.AvailableDomains, d => d.Name == "inventory");
        Assert.NotNull(seenTurn);
        Assert.Equal(inboxId, seenTurn.CorrelationId);
        Assert.DoesNotContain(seenTurn.AvailableTools, t => t.IsMutation);

        Assert.Equal(2, harness.QuotaStore.Reserves.Count);
        Assert.Equal(2, harness.QuotaStore.Settlements.Count);
        Assert.Equal([50L, 100L], harness.QuotaStore.Settlements.Select(s => s.ChargedUnits));
        Assert.Single(harness.StagingStore.StageCalls);
        Assert.Equal(
            TelegramOrdinaryDispatchTests.expectedBotKey,
            harness.StagingStore.StageCalls[0].BotKey
        );
        Assert.Equal("На складе 200 г хмеля.", harness.StagingStore.StageCalls[0].PlainText);

        var readDisposeIndex = events.IndexOf("ordinary-read-disposed");
        var claimIndex = events.IndexOf("claim");
        Assert.True(readDisposeIndex >= 0, "Expected read scope to be disposed.");
        Assert.True(claimIndex > readDisposeIndex, "Read scope must dispose before processing.");
    }

    [Fact]
    public async Task DispatchOnceAsync_is_single_flight_and_never_blocks_slash_or_reply_runtime_while_model_waits()
    {
        var inboxId = Guid.NewGuid();
        var modelEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var modelRelease = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var events = new List<string>();

        await using var harness = new OrdinaryRuntimeHarness(
            events,
            candidates:
            [
                new TelegramDispatchCandidate(
                    inboxId,
                    inboxId,
                    TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-10)
                ),
            ],
            inboxId: inboxId,
            text: "Привет",
            onTurn: async (_, _, ct) =>
            {
                modelEntered.SetResult();
                await modelRelease.Task.WaitAsync(ct);
                return new InventoryTurnModelStepResult(
                    Proposal: null,
                    FinalText: "Готово.",
                    Usage: new InventoryTokenUsage(30, 10, InventoryTokenUsageKind.Actual)
                );
            }
        );

        var runningOrdinary = harness.OrdinaryRuntime.DispatchOnceAsync();
        await modelEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var busyOutcome = await harness.OrdinaryRuntime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Busy, busyOutcome);
        Assert.Equal(1, harness.OrdinaryReader.Calls);

        // Slash + reply runtime runs independently while ordinary model call is blocked.
        harness.SlashDiscovery.NextInbox = [];
        harness.SlashDiscovery.NextReply = [];
        var slashOutcome = await harness.SlashRuntime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, slashOutcome);
        Assert.Equal(1, harness.SlashDiscovery.InboxCalls);
        Assert.Equal(1, harness.SlashDiscovery.ReplyCalls);

        modelRelease.SetResult();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, await runningOrdinary);

        harness.OrdinaryReader.NextCandidates = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
    }

    [Fact]
    public async Task DispatchOnceAsync_propagates_requested_cancellation_preserves_cursor_and_releases_gate()
    {
        var inboxId = Guid.NewGuid();
        var events = new List<string>();
        var candidate = new TelegramDispatchCandidate(
            inboxId,
            inboxId,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-15)
        );
        await using var harness = new OrdinaryRuntimeHarness(
            events,
            candidates: [candidate],
            inboxId: inboxId,
            text: "Сколько солода?"
        );

        // Pre-canceled token.
        using var preCanceled = new CancellationTokenSource();
        preCanceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.OrdinaryRuntime.DispatchOnceAsync(preCanceled.Token)
        );
        Assert.Equal(0, harness.OrdinaryReader.Calls);

        // Cancel during read.
        using var readCts = new CancellationTokenSource();
        harness.OrdinaryReader.OnRead = async ct =>
        {
            readCts.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.OrdinaryRuntime.DispatchOnceAsync(readCts.Token)
        );

        // Cancel during model processing leaves cursor unchanged and releases gate.
        using var modelCts = new CancellationTokenSource();
        harness.OrdinaryReader.OnRead = null;
        harness.OrdinaryReader.NextCandidates = [candidate];
        harness.OnTurnHandler = async (_, _, ct) =>
        {
            modelCts.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return new InventoryTurnModelStepResult(
                null,
                "never",
                new InventoryTokenUsage(1, 1, InventoryTokenUsageKind.Actual)
            );
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            harness.OrdinaryRuntime.DispatchOnceAsync(modelCts.Token)
        );

        // Subsequent call still passes null cursor and completes cleanly.
        harness.OnTurnHandler = null;
        harness.OrdinaryReader.NextCandidates = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Null(harness.OrdinaryReader.LastAfter);
    }

    [Fact]
    public async Task DispatchOnceAsync_handles_duplicate_lost_claim_and_stale_bound_message_without_calling_model()
    {
        var dupId = Guid.NewGuid();
        var lostId = Guid.NewGuid();
        var staleId = Guid.NewGuid();
        var events = new List<string>();

        await using var harness = new OrdinaryRuntimeHarness(
            events,
            candidates: [],
            inboxId: dupId,
            text: "дубль"
        );

        // 1. Duplicate update -> TryCompleteDuplicateAsync, no model, Healthy, advances cursor.
        var dupCandidate = new TelegramDispatchCandidate(
            dupId,
            dupId,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-30)
        );
        harness.OrdinaryReader.NextCandidates = [dupCandidate];
        harness.ConfigureItem(
            dupId,
            "дубль",
            TelegramConversationAppendDisposition.DuplicateUpdate,
            duplicateResult: true
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(0, harness.ModelCalls);
        Assert.Single(harness.StagingStore.DuplicateCalls);
        Assert.Empty(harness.StagingStore.StageCalls);

        // 2. Lost claim -> no model, Healthy, advances cursor.
        var lostCandidate = new TelegramDispatchCandidate(
            lostId,
            lostId,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-20)
        );
        harness.OrdinaryReader.NextCandidates = [lostCandidate];
        harness.ClaimRepo.ReturnNullForNext = true;
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(
            new TelegramDispatchCursor(dupCandidate.CreatedAtUtc, dupCandidate.QueueId),
            harness.OrdinaryReader.LastAfter
        );
        Assert.Equal(0, harness.ModelCalls);

        // 3. Stale/slash bound message -> no model, Healthy, advances cursor.
        var staleCandidate = new TelegramDispatchCandidate(
            staleId,
            staleId,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-10)
        );
        harness.OrdinaryReader.NextCandidates = [staleCandidate];
        harness.ConfigureItem(staleId, "/status", TelegramConversationAppendDisposition.Inserted);
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(
            new TelegramDispatchCursor(lostCandidate.CreatedAtUtc, lostCandidate.QueueId),
            harness.OrdinaryReader.LastAfter
        );
        Assert.Equal(0, harness.ModelCalls);

        // Next call carries cursor past staleCandidate.
        harness.OrdinaryReader.NextCandidates = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(
            new TelegramDispatchCursor(staleCandidate.CreatedAtUtc, staleCandidate.QueueId),
            harness.OrdinaryReader.LastAfter
        );
    }

    [Fact]
    public async Task DispatchOnceAsync_isolates_read_and_processing_failures_validates_page_and_manages_cursor()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var events = new List<string>();
        await using var harness = new OrdinaryRuntimeHarness(
            events,
            candidates: [],
            inboxId: id1,
            text: "первый"
        );

        var c1 = new TelegramDispatchCandidate(
            id1,
            id1,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-30)
        );
        var c2 = new TelegramDispatchCandidate(
            id2,
            id2,
            TelegramOrdinaryDispatchTests.baseUtc.AddSeconds(-20)
        );
        harness.ConfigureItem(id1, "первый", TelegramConversationAppendDisposition.Inserted);
        harness.OrdinaryReader.NextCandidates = [c1];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        var cursor1 = new TelegramDispatchCursor(c1.CreatedAtUtc, c1.QueueId);

        // Read throws -> Degraded, keeps cursor.
        harness.OrdinaryReader.ExceptionToThrow = new InvalidOperationException(
            TelegramOrdinaryDispatchTests.secretExceptionText
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(cursor1, harness.OrdinaryReader.LastAfter);

        // Unrequested OCE during read -> Degraded, keeps cursor.
        harness.OrdinaryReader.ExceptionToThrow = new OperationCanceledException(
            TelegramOrdinaryDispatchTests.secretExceptionText
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(cursor1, harness.OrdinaryReader.LastAfter);

        // Null page -> Degraded, keeps cursor.
        harness.OrdinaryReader.ExceptionToThrow = null;
        harness.OrdinaryReader.ReturnNull = true;
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(cursor1, harness.OrdinaryReader.LastAfter);

        // Bad page (> 1 candidate) -> Degraded, no processing, keeps cursor.
        harness.OrdinaryReader.ReturnNull = false;
        harness.OrdinaryReader.NextCandidates = [c1, c2];
        var claimsBefore = harness.ClaimRepo.Calls;
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(claimsBefore, harness.ClaimRepo.Calls);
        Assert.Equal(cursor1, harness.OrdinaryReader.LastAfter);

        // Invalid candidate shapes -> Degraded, no processing, keeps cursor.
        var badCandidates = new TelegramDispatchCandidate?[]
        {
            null,
            new(Guid.Empty, Guid.Empty, TelegramOrdinaryDispatchTests.baseUtc),
            new(Guid.NewGuid(), Guid.NewGuid(), TelegramOrdinaryDispatchTests.baseUtc),
            new(id2, id2, new DateTimeOffset(2026, 12, 31, 4, 0, 0, TimeSpan.FromHours(1))),
            new(id2, id2, DateTimeOffset.MinValue),
        };
        foreach (var bad in badCandidates)
        {
            harness.OrdinaryReader.NextCandidates = [bad!];
            Assert.Equal(
                TelegramRuntimeDispatchOutcome.Degraded,
                await harness.OrdinaryRuntime.DispatchOnceAsync()
            );
            Assert.Equal(claimsBefore, harness.ClaimRepo.Calls);
        }

        // Unexpected processing exception -> Degraded, advances cursor past c2, no immediate retry.
        harness.OrdinaryReader.NextCandidates = [c2];
        harness.ClaimRepo.ExceptionToThrow = new InvalidOperationException(
            TelegramOrdinaryDispatchTests.secretExceptionText
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(cursor1, harness.OrdinaryReader.LastAfter);

        // Next call sees cursor2 and resets cursor to null on empty page.
        harness.ClaimRepo.ExceptionToThrow = null;
        harness.OrdinaryReader.NextCandidates = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(
            new TelegramDispatchCursor(c2.CreatedAtUtc, c2.QueueId),
            harness.OrdinaryReader.LastAfter
        );

        // Following call starts from null again.
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Null(harness.OrdinaryReader.LastAfter);
    }

    [Fact]
    public async Task DispatchOnceAsync_handles_invalid_clock_and_lease_overflow_as_degraded()
    {
        var events = new List<string>();
        await using var nonUtcHarness = new OrdinaryRuntimeHarness(
            events,
            candidates: [],
            inboxId: Guid.NewGuid(),
            text: "x",
            clockUtc: new DateTimeOffset(2026, 12, 31, 4, 0, 0, TimeSpan.FromHours(2))
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await nonUtcHarness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(0, nonUtcHarness.OrdinaryReader.Calls);

        await using var overflowHarness = new OrdinaryRuntimeHarness(
            events,
            candidates: [],
            inboxId: Guid.NewGuid(),
            text: "x",
            clockUtc: DateTimeOffset.MaxValue.AddSeconds(-30)
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await overflowHarness.OrdinaryRuntime.DispatchOnceAsync()
        );
        Assert.Equal(0, overflowHarness.OrdinaryReader.Calls);
    }

    [Fact]
    public async Task Candidate_reader_ordinary_method_enforces_argument_guards()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(TelegramOrdinaryDispatchTests.unusedConnectionString)
            .Options;
        await using var db = new BrewBotDbContext(
            options,
            new FixedClock(TelegramOrdinaryDispatchTests.baseUtc)
        );
        ITelegramOrdinaryTextCandidateReader reader = new TelegramDispatchCandidateReader(db);

        foreach (var badBot in new[] { "", "   ", " bot", "bot ", "bot\0x" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                reader.ReadOrdinaryInboxCandidatesAsync(
                    badBot,
                    TelegramOrdinaryDispatchTests.baseUtc,
                    1,
                    null
                )
            );
        }

        await Assert.ThrowsAsync<ArgumentException>(() =>
            reader.ReadOrdinaryInboxCandidatesAsync(
                TelegramOrdinaryDispatchTests.expectedBotKey,
                new DateTimeOffset(2026, 12, 31, 4, 0, 0, TimeSpan.FromHours(1)),
                1,
                null
            )
        );

        foreach (var badLimit in new[] { -1, 0, 33 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                reader.ReadOrdinaryInboxCandidatesAsync(
                    TelegramOrdinaryDispatchTests.expectedBotKey,
                    TelegramOrdinaryDispatchTests.baseUtc,
                    badLimit,
                    null
                )
            );
        }

        await Assert.ThrowsAsync<ArgumentException>(() =>
            reader.ReadOrdinaryInboxCandidatesAsync(
                TelegramOrdinaryDispatchTests.expectedBotKey,
                TelegramOrdinaryDispatchTests.baseUtc,
                1,
                new TelegramDispatchCursor(TelegramOrdinaryDispatchTests.baseUtc, Guid.Empty)
            )
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            reader.ReadOrdinaryInboxCandidatesAsync(
                TelegramOrdinaryDispatchTests.expectedBotKey,
                TelegramOrdinaryDispatchTests.baseUtc,
                1,
                null,
                cts.Token
            )
        );
    }

    private static ServiceCollection CreateBaseServicesWithModels()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
        services.AddBrewBotApplication();
        services.AddSingleton<IInventoryTextTurnModel>(
            new ScriptedTurnModel((_, _, _) => throw new InvalidOperationException("unused"))
        );
        services.AddSingleton<IInventoryDomainDiscoveryModel>(
            new ScriptedDiscoveryModel(_ => throw new InvalidOperationException("unused"))
        );
        return services;
    }

    private sealed class OrdinaryRuntimeHarness : IAsyncDisposable
    {
        private readonly ServiceProvider provider;
        private readonly List<string> events;
        private readonly ScriptedBindRepo bindRepo;
        private readonly ScriptedAppendRepo appendRepo;
        private readonly ScriptedBoundReader boundReader;

        public OrdinaryRuntimeHarness(
            List<string> events,
            IReadOnlyList<TelegramDispatchCandidate> candidates,
            Guid inboxId,
            string text,
            string botToken = TelegramOrdinaryDispatchTests.validBotToken,
            DateTimeOffset? clockUtc = null,
            Func<
                InventoryDomainDiscoveryRequest,
                Task<InventoryDomainDiscoveryResult>
            >? onDiscovery = null,
            Func<
                InventoryTurnModelRequest,
                int,
                CancellationToken,
                Task<InventoryTurnModelStepResult>
            >? onTurn = null
        )
        {
            this.events = events;
            this.OrdinaryReader = new FakeOrdinaryCandidateReader(candidates, events);
            this.SlashDiscovery = new FakeSlashDiscoveryReader();
            this.ClaimRepo = new ScriptedClaimRepo(events);
            this.bindRepo = new ScriptedBindRepo(events);
            this.appendRepo = new ScriptedAppendRepo(events);
            this.boundReader = new ScriptedBoundReader(events);
            this.StagingStore = new ScriptedStagingStore(events);
            this.QuotaStore = new ScriptedQuotaStore(events);
            this.Sender = new SpySender();
            this.OnTurnHandler = onTurn;

            var services = new ServiceCollection();
            services.AddSingleton<TimeProvider>(
                new FixedClock(clockUtc ?? TelegramOrdinaryDispatchTests.baseUtc)
            );
            services.AddBrewBotPersistence(TelegramOrdinaryDispatchTests.unusedConnectionString);
            services.AddBrewBotApplication();
            services.AddSingleton<IInventoryDomainDiscoveryModel>(
                new ScriptedDiscoveryModel(req =>
                {
                    this.ModelCalls++;
                    return onDiscovery is not null
                        ? onDiscovery(req)
                        : Task.FromResult(
                            new InventoryDomainDiscoveryResult(
                                SelectedDomain: "inventory",
                                FinalText: null,
                                Usage: new InventoryTokenUsage(
                                    20,
                                    10,
                                    InventoryTokenUsageKind.Actual
                                )
                            )
                        );
                })
            );
            services.AddSingleton<IInventoryTextTurnModel>(
                new ScriptedTurnModel(
                    (req, callIndex, ct) =>
                    {
                        this.ModelCalls++;
                        if (this.OnTurnHandler is not null)
                        {
                            return this.OnTurnHandler(req, callIndex, ct);
                        }

                        return Task.FromResult(
                            new InventoryTurnModelStepResult(
                                Proposal: null,
                                FinalText: "Ответ.",
                                Usage: new InventoryTokenUsage(
                                    40,
                                    10,
                                    InventoryTokenUsageKind.Actual
                                )
                            )
                        );
                    }
                )
            );
            services.AddTelegramRuntime(
                botToken,
                TelegramOrdinaryDispatchTests.validWebhookSecret,
                TelegramOrdinaryDispatchTests.defaultSettings
            );

            services.Replace(ServiceDescriptor.Singleton<ITelegramPlainTextSender>(this.Sender));
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramOrdinaryTextCandidateReader>(
                    _ => new ScopeTrackingOrdinaryReader(this.OrdinaryReader, this.events)
                )
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramDispatchCandidateReader>(_ => this.SlashDiscovery)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramInboxClaimRepository>(_ => this.ClaimRepo)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramInboxBindRepository>(_ => this.bindRepo)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramConversationAppendRepository>(_ =>
                    this.appendRepo
                )
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramInboxBoundReader>(_ => this.boundReader)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramSlashReplyStagingStore>(_ => this.StagingStore)
            );
            services.Replace(
                ServiceDescriptor.Scoped<IAiQuotaReservationStore>(_ => this.QuotaStore)
            );

            this.ConfigureItem(inboxId, text, TelegramConversationAppendDisposition.Inserted);

            this.provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            );
            this.SlashRuntime = this.provider.GetRequiredService<ITelegramRuntime>();
            this.OrdinaryRuntime = this.provider.GetRequiredService<ITelegramOrdinaryTextRuntime>();
        }

        public ITelegramRuntime SlashRuntime { get; }
        public ITelegramOrdinaryTextRuntime OrdinaryRuntime { get; }
        public FakeOrdinaryCandidateReader OrdinaryReader { get; }
        public FakeSlashDiscoveryReader SlashDiscovery { get; }
        public ScriptedClaimRepo ClaimRepo { get; }
        public ScriptedStagingStore StagingStore { get; }
        public ScriptedQuotaStore QuotaStore { get; }
        public SpySender Sender { get; }
        public int ModelCalls { get; private set; }
        public Func<
            InventoryTurnModelRequest,
            int,
            CancellationToken,
            Task<InventoryTurnModelStepResult>
        >? OnTurnHandler { get; set; }

        public void ConfigureItem(
            Guid inboxId,
            string text,
            TelegramConversationAppendDisposition disposition,
            bool duplicateResult = false
        )
        {
            var fence = new TelegramInboxLeaseFence(
                inboxId,
                Guid.NewGuid(),
                1L,
                TelegramOrdinaryDispatchTests.baseUtc.AddMinutes(2)
            );
            var refreshedFence = fence with { ConcurrencyVersion = 2L };
            var bind = new TelegramInboxBindReceipt(
                refreshedFence,
                TelegramOrdinaryDispatchTests.ownerUserId,
                TelegramOrdinaryDispatchTests.identityId
            );
            var append = new TelegramConversationAppendReceipt(
                TelegramOrdinaryDispatchTests.messageId,
                TelegramOrdinaryDispatchTests.conversationId,
                disposition
            );
            var bound = new TelegramInboxBoundMessage(
                new TelegramSlashMessage(
                    inboxId,
                    TelegramOrdinaryDispatchTests.senderTelegramUserId,
                    TelegramOrdinaryDispatchTests.senderTelegramUserId,
                    TelegramOrdinaryDispatchTests.ownerUserId,
                    text
                )
                {
                    VerifiedBotKey = TelegramOrdinaryDispatchTests.expectedBotKey,
                },
                TelegramOrdinaryDispatchTests.telegramMessageId
            );
            this.ClaimRepo.NextFence = fence;
            this.bindRepo.NextReceipt = bind;
            this.appendRepo.NextReceipt = append;
            this.boundReader.NextMessage = bound;
            this.StagingStore.StageResult = true;
            this.StagingStore.DuplicateResult = duplicateResult;
        }

        public ValueTask DisposeAsync() => this.provider.DisposeAsync();
    }

    private sealed class FixedClock(DateTimeOffset nowUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => nowUtc;
    }

    private sealed class DummyOrdinaryRuntime : ITelegramOrdinaryTextRuntime
    {
        public Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy);
    }

    private sealed class DummyActorContext : IApplicationActorContext
    {
        public Guid UserId => Guid.Empty;
        public bool CanMutateDomain => false;
    }

    private sealed class SpySender : ITelegramPlainTextSender
    {
        public int Calls { get; private set; }

        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            return Task.FromResult(
                new TelegramPlainTextSendResult(TelegramPlainTextSendStatus.Sent, 1L)
            );
        }
    }

    private sealed class ScopeTrackingOrdinaryReader(
        FakeOrdinaryCandidateReader inner,
        List<string> events
    ) : ITelegramOrdinaryTextCandidateReader, IAsyncDisposable
    {
        public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadOrdinaryInboxCandidatesAsync(
            string botKey,
            DateTimeOffset nowUtc,
            int limit,
            TelegramDispatchCursor? after,
            CancellationToken cancellationToken = default
        ) =>
            inner.ReadOrdinaryInboxCandidatesAsync(botKey, nowUtc, limit, after, cancellationToken);

        public ValueTask DisposeAsync()
        {
            events.Add("ordinary-read-disposed");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeOrdinaryCandidateReader(
        IReadOnlyList<TelegramDispatchCandidate> initial,
        List<string>? events = null
    ) : ITelegramOrdinaryTextCandidateReader
    {
        public IReadOnlyList<TelegramDispatchCandidate> NextCandidates { get; set; } = initial;
        public int Calls { get; private set; }
        public string? LastBotKey { get; private set; }
        public DateTimeOffset? LastNowUtc { get; private set; }
        public int LastLimit { get; private set; }
        public TelegramDispatchCursor? LastAfter { get; private set; }
        public bool ReturnNull { get; set; }
        public Exception? ExceptionToThrow { get; set; }
        public Func<
            CancellationToken,
            Task<IReadOnlyList<TelegramDispatchCandidate>>
        >? OnRead { get; set; }

        public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadOrdinaryInboxCandidatesAsync(
            string botKey,
            DateTimeOffset nowUtc,
            int limit,
            TelegramDispatchCursor? after,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastBotKey = botKey;
            this.LastNowUtc = nowUtc;
            this.LastLimit = limit;
            this.LastAfter = after;
            events?.Add("ordinary-read");

            if (this.OnRead is not null)
            {
                return this.OnRead(cancellationToken);
            }

            if (this.ExceptionToThrow is not null)
            {
                return Task.FromException<IReadOnlyList<TelegramDispatchCandidate>>(
                    this.ExceptionToThrow
                );
            }

            return Task.FromResult(this.ReturnNull ? null! : this.NextCandidates);
        }
    }

    private sealed class FakeSlashDiscoveryReader : ITelegramDispatchCandidateReader
    {
        public IReadOnlyList<TelegramDispatchCandidate> NextInbox { get; set; } = [];
        public IReadOnlyList<TelegramDispatchCandidate> NextReply { get; set; } = [];
        public int InboxCalls { get; private set; }
        public int ReplyCalls { get; private set; }

        public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesAsync(
            string botKey,
            DateTimeOffset nowUtc,
            int limit,
            TelegramDispatchCursor? after,
            CancellationToken cancellationToken = default
        )
        {
            this.InboxCalls++;
            return Task.FromResult(this.NextInbox);
        }

        public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadReplyCandidatesAsync(
            string botKey,
            DateTimeOffset nowUtc,
            int limit,
            TelegramDispatchCursor? after,
            CancellationToken cancellationToken = default
        )
        {
            this.ReplyCalls++;
            return Task.FromResult(this.NextReply);
        }
    }

    private sealed class ScriptedClaimRepo(List<string> events) : ITelegramInboxClaimRepository
    {
        public TelegramInboxLeaseFence? NextFence { get; set; }
        public bool ReturnNullForNext { get; set; }
        public Exception? ExceptionToThrow { get; set; }
        public int Calls { get; private set; }
        public string? LastBotKey { get; private set; }
        public TimeSpan? LastLeaseDuration { get; private set; }

        public Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastBotKey = botKey;
            this.LastLeaseDuration = leaseDuration;
            events.Add("claim");

            if (this.ExceptionToThrow is not null)
            {
                return Task.FromException<TelegramInboxLeaseFence?>(this.ExceptionToThrow);
            }

            if (this.ReturnNullForNext)
            {
                this.ReturnNullForNext = false;
                return Task.FromResult<TelegramInboxLeaseFence?>(null);
            }

            return Task.FromResult(this.NextFence);
        }
    }

    private sealed class ScriptedBindRepo(List<string> events) : ITelegramInboxBindRepository
    {
        public TelegramInboxBindReceipt? NextReceipt { get; set; }

        public Task<TelegramInboxBindReceipt?> TryBindAsync(
            string botKey,
            TelegramInboxLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("bind");
            return Task.FromResult(this.NextReceipt);
        }
    }

    private sealed class ScriptedAppendRepo(List<string> events)
        : ITelegramConversationAppendRepository
    {
        public TelegramConversationAppendReceipt? NextReceipt { get; set; }

        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("append");
            return Task.FromResult(this.NextReceipt);
        }
    }

    private sealed class ScriptedBoundReader(List<string> events) : ITelegramInboxBoundReader
    {
        public TelegramInboxBoundMessage? NextMessage { get; set; }

        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("bound-read");
            return Task.FromResult(this.NextMessage);
        }
    }

    private sealed class ScriptedStagingStore(List<string> events) : ITelegramSlashReplyStagingStore
    {
        public bool StageResult { get; set; } = true;
        public bool DuplicateResult { get; set; }
        public List<(string BotKey, string PlainText)> StageCalls { get; } = [];
        public List<string> DuplicateCalls { get; } = [];

        public Task<bool> TryStageAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            string plainText,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("stage");
            this.StageCalls.Add((botKey, plainText));
            return Task.FromResult(this.StageResult);
        }

        public Task<bool> TryCompleteDuplicateAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            CancellationToken cancellationToken = default
        )
        {
            events.Add("complete-duplicate");
            this.DuplicateCalls.Add(botKey);
            return Task.FromResult(this.DuplicateResult);
        }
    }

    private sealed class ScriptedQuotaStore(List<string> events) : IAiQuotaReservationStore
    {
        public List<(Guid OwnerId, Guid AttemptId, int RequestedUnits)> Reserves { get; } = [];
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
            events.Add("quota-reserve");
            this.Reserves.Add((ownerId, attemptId, requestedUnits));
            return Task.FromResult(
                AiQuotaReservationResult.Granted(
                    Math.Min(requestedUnits, dailyLimit),
                    TelegramOrdinaryDispatchTests.usageDay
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
            events.Add("quota-settle");
            this.Settlements.Add((ownerId, attemptId, chargedUnits));
            return Task.FromResult(
                AiQuotaSettlementResult.Settled(
                    chargedUnits,
                    TelegramOrdinaryDispatchTests.usageDay
                )
            );
        }
    }

    private sealed class ScriptedDiscoveryModel(
        Func<InventoryDomainDiscoveryRequest, Task<InventoryDomainDiscoveryResult>> handler
    ) : IInventoryDomainDiscoveryModel
    {
        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request);
    }

    private sealed class ScriptedTurnModel(
        Func<
            InventoryTurnModelRequest,
            int,
            CancellationToken,
            Task<InventoryTurnModelStepResult>
        > handler
    ) : IInventoryTextTurnModel
    {
        private int calls;

        public Task<InventoryTurnModelStepResult> StepAsync(
            InventoryTurnModelRequest request,
            CancellationToken cancellationToken = default
        ) => handler(request, this.calls++, cancellationToken);
    }
}
