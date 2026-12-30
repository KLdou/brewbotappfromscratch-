using System.Globalization;
using System.Reflection;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramSlashExecutorTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 550001L;
    private const long telegramMessageId = 90001L;
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_slash_scope_test;Username=unused";

    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid userB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid identityA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid identityB = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid inboxId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid otherInboxId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid leaseToken = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly DateTimeOffset leaseUntil = new(2026, 12, 30, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AddTelegramSlashReads_rejects_preconfigured_actor_context_and_double_registration()
    {
        var withActor = new ServiceCollection();
        withActor.AddScoped<IApplicationActorContext>(_ => new FixedActorContext(userA, true));

        Assert.Throws<InvalidOperationException>(() => withActor.AddTelegramSlashReads());

        var withInternalActor = new ServiceCollection();
        withInternalActor.AddScoped<TelegramSlashReadActorContext>();

        Assert.Throws<InvalidOperationException>(() => withInternalActor.AddTelegramSlashReads());

        var doubleRegister = new ServiceCollection();
        doubleRegister.AddBrewBotApplication();
        doubleRegister.AddBrewBotPersistence(unusedConnectionString);
        doubleRegister.AddTelegramSlashReads();

        Assert.Throws<InvalidOperationException>(() => doubleRegister.AddTelegramSlashReads());
    }

    [Fact]
    public async Task AddTelegramSlashReads_builds_complete_internal_graph_without_public_surface_or_model_registration()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();

        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(IInventoryTextTurnModel)
        );

        var telegramTypes = typeof(TelegramSlashExecutor)
            .Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(TelegramSlashExecutor).Namespace)
            .Where(type => type.Name.StartsWith("TelegramSlash", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(telegramTypes);
        Assert.All(telegramTypes, type => Assert.False(type.IsPublic));

        var ctors = typeof(TelegramSlashExecutor).GetConstructors(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
        );
        var ctor = Assert.Single(ctors);
        var parameter = Assert.Single(ctor.GetParameters());
        Assert.Equal(typeof(IServiceScopeFactory), parameter.ParameterType);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        Assert.NotNull(provider.GetRequiredService<TelegramSlashExecutor>());

        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();

        var actor1 = scope1.ServiceProvider.GetRequiredService<IApplicationActorContext>();
        var actor2 = scope2.ServiceProvider.GetRequiredService<IApplicationActorContext>();
        Assert.NotSame(actor1, actor2);
        Assert.Equal(Guid.Empty, actor1.UserId);
        Assert.False(actor1.CanMutateDomain);

        Assert.IsType<TelegramInboxReceiver>(
            scope1.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>()
        );
        Assert.IsType<TelegramInboxClaimRepository>(
            scope1.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>()
        );
        Assert.IsType<TelegramInboxBindRepository>(
            scope1.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>()
        );
        Assert.IsType<TelegramInboxBoundReader>(
            scope1.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>()
        );
        Assert.IsType<TelegramIdentityReadRepository>(
            scope1.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>()
        );
        Assert.IsType<BrewDayReadHandler>(
            scope1.ServiceProvider.GetRequiredService<IBrewDayReadHandler>()
        );
        Assert.IsType<BrewDaySlashRouter>(
            scope1.ServiceProvider.GetRequiredService<IBrewDaySlashRouter>()
        );
        Assert.IsType<TelegramSlashDispatcher>(
            scope1.ServiceProvider.GetRequiredService<ITelegramSlashDispatcher>()
        );
    }

    [Fact]
    public void ReadActorContext_starts_empty_initializes_once_and_never_allows_mutations()
    {
        var actor = new TelegramSlashReadActorContext();
        Assert.Equal(Guid.Empty, actor.UserId);
        Assert.False(actor.CanMutateDomain);

        Assert.Throws<ArgumentException>(() => actor.Initialize(Guid.Empty));
        Assert.Equal(Guid.Empty, actor.UserId);
        Assert.False(actor.CanMutateDomain);

        actor.Initialize(userA);
        Assert.Equal(userA, actor.UserId);
        Assert.False(actor.CanMutateDomain);

        Assert.Throws<InvalidOperationException>(() => actor.Initialize(userA));
        Assert.Throws<InvalidOperationException>(() => actor.Initialize(userB));
        Assert.Equal(userA, actor.UserId);
        Assert.False(actor.CanMutateDomain);
    }

    [Fact]
    public async Task DisabledTurnModel_throws_when_invoked()
    {
        var request = new InventoryTurnModelRequest(inboxId, "hello", [], 100, []);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TelegramSlashDisabledTurnModel.Instance.StepAsync(request)
        );
    }

    [Fact]
    public async Task TryExecuteAsync_status_without_target_uses_three_distinct_scopes_and_returns_clarification()
    {
        var bound = CreateBoundMessage(inboxId, senderUserId, userA, "/status", telegramMessageId);
        var receipt = CreateReceipt(inboxId, userA, identityA);
        var reader = new ScriptedBoundReader(bound, bound);
        var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
        var events = new List<string>();
        var markerIds = new List<Guid>();
        var modelResolved = false;

        await using var provider = BuildOfflineProvider(
            reader,
            resolver,
            services =>
            {
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                });
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramInboxBoundReader>(
                        sp => new TrackingBoundReader(
                            reader,
                            events,
                            markerIds,
                            sp.GetRequiredService<ScopeMarker>()
                        )
                    )
                );
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramSlashDispatcher>(sp => new TrackingDispatcher(
                        new TelegramSlashDispatcher(
                            sp.GetRequiredService<ITelegramIdentityResolver>(),
                            sp.GetRequiredService<IApplicationActorContext>(),
                            sp.GetRequiredService<IBrewDaySlashRouter>()
                        ),
                        events,
                        markerIds,
                        sp.GetRequiredService<ScopeMarker>(),
                        sp.GetRequiredService<IApplicationActorContext>()
                    ))
                );
                services.AddScoped<ScopeMarker>(_ => new ScopeMarker(events));
            }
        );

        var executor = provider.GetRequiredService<TelegramSlashExecutor>();
        var result = await executor.TryExecuteAsync(
            botKey,
            receipt,
            target: null,
            inventoryGroupEnabled: true
        );

        Assert.NotNull(result);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(inboxId, result.CorrelationId);
        Assert.NotNull(result.BrewDayReadResult);
        Assert.Equal(BrewDayReadOutcome.SessionSelectionRequired, result.BrewDayReadResult.Outcome);
        Assert.Equal(2, reader.Calls);
        Assert.Equal(2, resolver.Calls);
        Assert.False(modelResolved);
        Assert.Equal(3, markerIds.Distinct().Count());
        Assert.Equal(
            [
                "read-enter",
                "read-exit",
                "scope-disposed",
                "dispatch-enter",
                "dispatch-exit",
                "scope-disposed",
                "read-enter",
                "read-exit",
                "scope-disposed",
            ],
            events
        );
    }

    [Fact]
    public async Task TryExecuteAsync_routes_status_timers_stock_unknown_and_non_slash_without_resolving_model()
    {
        var modelResolved = false;
        var progressQueries = new StubBrewSessionProgressQueries(sessionId);
        var reminderQueries = new StubSessionReminderReadQueries(sessionId);
        var toolAdapter = new StubInventoryToolAdapter();
        var scope = new InventoryTurnConversationScope(
            botKey,
            senderUserId.ToString(CultureInfo.InvariantCulture),
            "main"
        );
        var target = new BrewDayReadTarget(userA, scope, sessionId, RemindersOffset: 0);

        var cases = new[]
        {
            ("/status", (BrewDayReadTarget?)null, true, BrewDaySlashRouteOutcome.BrewDayRead),
            ("/timers", (BrewDayReadTarget?)null, true, BrewDaySlashRouteOutcome.BrewDayRead),
            ("/status", target, true, BrewDaySlashRouteOutcome.BrewDayRead),
            ("/timers", target, true, BrewDaySlashRouteOutcome.BrewDayRead),
            ("/stock", (BrewDayReadTarget?)null, true, BrewDaySlashRouteOutcome.InventoryTurn),
            ("/stock", (BrewDayReadTarget?)null, false, BrewDaySlashRouteOutcome.InventoryTurn),
            (
                "/unknown",
                (BrewDayReadTarget?)null,
                true,
                BrewDaySlashRouteOutcome.UnsupportedSlashCommand
            ),
            ("show my stock", (BrewDayReadTarget?)null, true, BrewDaySlashRouteOutcome.NotACommand),
        };

        foreach (var (text, caseTarget, inventoryEnabled, expectedOutcome) in cases)
        {
            var progressCallsBefore = progressQueries.Calls;
            var reminderCallsBefore = reminderQueries.Calls;
            var toolCallsBefore = toolAdapter.GetDetailedCalls;
            var bound = CreateBoundMessage(inboxId, senderUserId, userA, text, telegramMessageId);
            var receipt = CreateReceipt(inboxId, userA, identityA);
            var reader = new ScriptedBoundReader(bound, bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));

            await using var provider = BuildOfflineProvider(
                reader,
                resolver,
                services =>
                {
                    services.AddScoped<IInventoryTextTurnModel>(_ =>
                    {
                        modelResolved = true;
                        throw new InvalidOperationException("DI model must never be resolved.");
                    });
                    services.Replace(
                        ServiceDescriptor.Singleton<IBrewSessionProgressQueries>(progressQueries)
                    );
                    services.Replace(
                        ServiceDescriptor.Singleton<ISessionReminderReadQueries>(reminderQueries)
                    );
                    services.Replace(
                        ServiceDescriptor.Singleton<IInventoryToolAdapter>(toolAdapter)
                    );
                }
            );

            var executor = provider.GetRequiredService<TelegramSlashExecutor>();
            var result = await executor.TryExecuteAsync(
                botKey,
                receipt,
                caseTarget,
                inventoryEnabled
            );

            Assert.NotNull(result);
            Assert.Equal(expectedOutcome, result.Outcome);
            Assert.Equal(inboxId, result.CorrelationId);
            Assert.False(modelResolved);

            if ((text == "/status" || text == "/timers") && caseTarget is null)
            {
                Assert.Equal(
                    BrewDayReadOutcome.SessionSelectionRequired,
                    result.BrewDayReadResult?.Outcome
                );
                Assert.Equal(progressCallsBefore, progressQueries.Calls);
                Assert.Equal(reminderCallsBefore, reminderQueries.Calls);
            }
            else if (text == "/status" && caseTarget is not null)
            {
                Assert.Equal(BrewDayReadOutcome.Status, result.BrewDayReadResult?.Outcome);
                Assert.NotNull(result.BrewDayReadResult?.Status);
                Assert.Equal(sessionId, result.BrewDayReadResult.Status.BrewSessionId);
                Assert.Equal("InProgress", result.BrewDayReadResult.Status.Status);
                Assert.Equal(1, result.BrewDayReadResult.Status.CompletedStepCount);
                Assert.Equal(3, result.BrewDayReadResult.Status.TotalStepCount);
                Assert.Equal(progressCallsBefore + 1, progressQueries.Calls);
                Assert.Equal(reminderCallsBefore, reminderQueries.Calls);
            }
            else if (text == "/timers" && caseTarget is not null)
            {
                Assert.Equal(BrewDayReadOutcome.Timers, result.BrewDayReadResult?.Outcome);
                Assert.NotNull(result.BrewDayReadResult?.Timers);
                Assert.Equal(sessionId, result.BrewDayReadResult.Timers.BrewSessionId);
                Assert.Equal(0, result.BrewDayReadResult.Timers.Offset);
                Assert.Equal(0, result.BrewDayReadResult.Timers.TotalCount);
                Assert.Equal(progressCallsBefore, progressQueries.Calls);
                Assert.Equal(reminderCallsBefore + 1, reminderQueries.Calls);
            }
            else if (text == "/stock" && inventoryEnabled)
            {
                Assert.Equal(
                    InventoryTurnOutcome.StockDetailed,
                    result.InventoryTurnResult?.Outcome
                );
                Assert.Equal(0, result.InventoryTurnResult?.ModelStepsExecuted);
                Assert.Equal(toolCallsBefore + 1, toolAdapter.GetDetailedCalls);
            }
            else if (text == "/stock" && !inventoryEnabled)
            {
                Assert.Equal(
                    InventoryTurnOutcome.PermissionDenied,
                    result.InventoryTurnResult?.Outcome
                );
                Assert.Equal(toolCallsBefore, toolAdapter.GetDetailedCalls);
            }
        }
    }

    public static TheoryData<
        string,
        string,
        BrewDayReadTarget,
        BrewDayReadOutcome
    > MismatchedTargetCases()
    {
        var validChat = senderUserId.ToString(CultureInfo.InvariantCulture);
        var otherChat = (senderUserId + 1).ToString(CultureInfo.InvariantCulture);
        var validScope = new InventoryTurnConversationScope(botKey, validChat, "main");
        var data = new TheoryData<string, string, BrewDayReadTarget, BrewDayReadOutcome>();
        foreach (var command in new[] { "/status", "/timers" })
        {
            data.Add(
                "wrong bot",
                command,
                new BrewDayReadTarget(
                    userA,
                    validScope with
                    {
                        BotKey = "other-bot",
                    },
                    sessionId,
                    RemindersOffset: 0
                ),
                BrewDayReadOutcome.PermissionDenied
            );
            data.Add(
                "wrong chat",
                command,
                new BrewDayReadTarget(
                    userA,
                    validScope with
                    {
                        ChatKey = otherChat,
                    },
                    sessionId,
                    RemindersOffset: 0
                ),
                BrewDayReadOutcome.PermissionDenied
            );
            data.Add(
                "wrong channel",
                command,
                new BrewDayReadTarget(
                    userA,
                    validScope with
                    {
                        ChannelOrThreadKey = "thread-2",
                    },
                    sessionId,
                    RemindersOffset: 0
                ),
                BrewDayReadOutcome.PermissionDenied
            );
            data.Add(
                "wrong owner",
                command,
                new BrewDayReadTarget(userB, validScope, sessionId, RemindersOffset: 0),
                BrewDayReadOutcome.PermissionDenied
            );
            data.Add(
                "null target scope",
                command,
                new BrewDayReadTarget(
                    userA,
                    ConversationScope: null,
                    sessionId,
                    RemindersOffset: 0
                ),
                BrewDayReadOutcome.InvalidRequest
            );
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MismatchedTargetCases))]
    public async Task TryExecuteAsync_denies_mismatched_scope_or_owner_target_without_querying(
        string _,
        string command,
        BrewDayReadTarget target,
        BrewDayReadOutcome expectedOutcome
    )
    {
        var progressQueries = new StubBrewSessionProgressQueries(sessionId);
        var reminderQueries = new StubSessionReminderReadQueries(sessionId);
        var bound = CreateBoundMessage(inboxId, senderUserId, userA, command, telegramMessageId);
        var receipt = CreateReceipt(inboxId, userA, identityA);
        var reader = new ScriptedBoundReader(bound, bound);
        var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));

        await using var provider = BuildOfflineProvider(
            reader,
            resolver,
            services =>
            {
                services.Replace(
                    ServiceDescriptor.Singleton<IBrewSessionProgressQueries>(progressQueries)
                );
                services.Replace(
                    ServiceDescriptor.Singleton<ISessionReminderReadQueries>(reminderQueries)
                );
            }
        );

        var result = await provider
            .GetRequiredService<TelegramSlashExecutor>()
            .TryExecuteAsync(botKey, receipt, target, inventoryGroupEnabled: true);

        Assert.NotNull(result);
        Assert.Equal(BrewDaySlashRouteOutcome.BrewDayRead, result.Outcome);
        Assert.Equal(inboxId, result.CorrelationId);
        Assert.Equal(expectedOutcome, result.BrewDayReadResult?.Outcome);
        Assert.Equal(0, progressQueries.Calls);
        Assert.Equal(0, reminderQueries.Calls);
    }

    [Fact]
    public async Task TryExecuteAsync_overwrites_bound_message_verified_bot_key_from_lookup_key()
    {
        var validChat = senderUserId.ToString(CultureInfo.InvariantCulture);
        var forgedScope = new InventoryTurnConversationScope("forged-bot", validChat, "main");
        var lookupScope = new InventoryTurnConversationScope(botKey, validChat, "main");
        var rawBound = CreateBoundMessage(
            inboxId,
            senderUserId,
            userA,
            "/status",
            telegramMessageId
        );
        var forgedBound = rawBound with
        {
            Message = rawBound.Message with { VerifiedBotKey = "forged-bot" },
        };
        var receipt = CreateReceipt(inboxId, userA, identityA);

        var forgedProgress = new StubBrewSessionProgressQueries(sessionId);
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedBoundReader(forgedBound, forgedBound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA)),
                services =>
                    services.Replace(
                        ServiceDescriptor.Singleton<IBrewSessionProgressQueries>(forgedProgress)
                    )
            )
        )
        {
            var denied = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(
                    botKey,
                    receipt,
                    new BrewDayReadTarget(userA, forgedScope, sessionId, RemindersOffset: 0),
                    inventoryGroupEnabled: true
                );

            Assert.NotNull(denied);
            Assert.Equal(BrewDayReadOutcome.PermissionDenied, denied.BrewDayReadResult?.Outcome);
            Assert.Equal(0, forgedProgress.Calls);
        }

        var lookupProgress = new StubBrewSessionProgressQueries(sessionId);
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedBoundReader(forgedBound, forgedBound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA)),
                services =>
                    services.Replace(
                        ServiceDescriptor.Singleton<IBrewSessionProgressQueries>(lookupProgress)
                    )
            )
        )
        {
            var allowed = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(
                    botKey,
                    receipt,
                    new BrewDayReadTarget(userA, lookupScope, sessionId, RemindersOffset: 0),
                    inventoryGroupEnabled: true
                );

            Assert.NotNull(allowed);
            Assert.Equal(BrewDayReadOutcome.Status, allowed.BrewDayReadResult?.Outcome);
            Assert.Equal(1, lookupProgress.Calls);
        }
    }

    [Fact]
    public async Task TryExecuteAsync_returns_null_on_denial_before_during_or_after_and_skips_unneeded_work()
    {
        var receipt = CreateReceipt(inboxId, userA, identityA);
        var bound = CreateBoundMessage(inboxId, senderUserId, userA, "/status", telegramMessageId);

        // 1. Denied before dispatch (initial read returns null)
        var initialNullReader = new ScriptedBoundReader(new TelegramInboxBoundMessage?[] { null });
        var resolverBefore = new ScriptedIdentityResolver(
            new TelegramIdentityLink(userA, identityA)
        );
        await using (var provider = BuildOfflineProvider(initialNullReader, resolverBefore))
        {
            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
            Assert.Equal(1, initialNullReader.Calls);
            Assert.Equal(0, resolverBefore.Calls);
        }

        // 2. Denied during dispatch (resolver denies -> dispatcher returns null -> no re-read)
        var dispatchNullReader = new ScriptedBoundReader(bound, bound);
        var denyingResolver = new ScriptedIdentityResolver(result: null);
        await using (var provider = BuildOfflineProvider(dispatchNullReader, denyingResolver))
        {
            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
            Assert.Equal(1, dispatchNullReader.Calls);
            Assert.Equal(1, denyingResolver.Calls);
        }

        // 3. Denied after dispatch (re-read returns null)
        var rereadNullReader = new ScriptedBoundReader(bound, null);
        var resolverAfter = new ScriptedIdentityResolver(
            new TelegramIdentityLink(userA, identityA)
        );
        await using (var provider = BuildOfflineProvider(rereadNullReader, resolverAfter))
        {
            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
            Assert.Equal(2, rereadNullReader.Calls);
            Assert.Equal(2, resolverAfter.Calls);
        }
    }

    [Fact]
    public async Task TryExecuteAsync_returns_null_on_mismatched_reread_message_or_correlation()
    {
        var receipt = CreateReceipt(inboxId, userA, identityA);
        var initial = CreateBoundMessage(
            inboxId,
            senderUserId,
            userA,
            "/status",
            telegramMessageId
        );

        var mismatchedRereads = new[]
        {
            CreateBoundMessage(inboxId, senderUserId, userA, "/status", telegramMessageId + 1),
            CreateBoundMessage(inboxId, senderUserId, userA, "/STATUS", telegramMessageId),
            CreateBoundMessage(inboxId, senderUserId + 1, userA, "/status", telegramMessageId),
            CreateBoundMessage(
                inboxId,
                senderUserId,
                userA,
                "/status",
                telegramMessageId,
                privateChatId: senderUserId + 1
            ),
            CreateBoundMessage(inboxId, senderUserId, userB, "/status", telegramMessageId),
            CreateBoundMessage(otherInboxId, senderUserId, userA, "/status", telegramMessageId),
        };

        foreach (var reread in mismatchedRereads)
        {
            var reader = new ScriptedBoundReader(initial, reread);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(reader, resolver);

            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
            Assert.Equal(2, reader.Calls);
        }

        // Dispatcher returns mismatched correlation -> null.
        var okReader = new ScriptedBoundReader(initial, initial);
        var okResolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
        await using (
            var provider = BuildOfflineProvider(
                okReader,
                okResolver,
                services =>
                    services.Replace(
                        ServiceDescriptor.Scoped<ITelegramSlashDispatcher>(_ => new FixedDispatcher(
                            BrewDaySlashRouteResult.UnsupportedSlashCommand(otherInboxId)
                        ))
                    )
            )
        )
        {
            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
        }

        // Initial bound message incompatible with receipt -> null without dispatching.
        var badInitialCases = new[]
        {
            CreateBoundMessage(otherInboxId, senderUserId, userA, "/status", telegramMessageId),
            CreateBoundMessage(inboxId, senderUserId, userB, "/status", telegramMessageId),
            CreateBoundMessage(inboxId, senderUserId, userA, "/status", 0L),
            CreateBoundMessage(
                inboxId,
                senderUserId,
                userA,
                "/status",
                telegramMessageId,
                privateChatId: -100L
            ),
            CreateBoundMessage(inboxId, senderUserId, userA, "   ", telegramMessageId),
        };

        foreach (var badInitial in badInitialCases)
        {
            var reader = new ScriptedBoundReader(badInitial);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(reader, resolver);

            var result = await provider
                .GetRequiredService<TelegramSlashExecutor>()
                .TryExecuteAsync(botKey, receipt, null, true);

            Assert.Null(result);
            Assert.Equal(1, reader.Calls);
            Assert.Equal(0, resolver.Calls);
        }
    }

    [Fact]
    public async Task TryExecuteAsync_propagates_errors_and_cancellation()
    {
        var receipt = CreateReceipt(inboxId, userA, identityA);
        var bound = CreateBoundMessage(inboxId, senderUserId, userA, "/status", telegramMessageId);

        // Pre-canceled token stops before calling bound reader.
        using (var canceledCts = new CancellationTokenSource())
        {
            canceledCts.Cancel();
            var reader = new ScriptedBoundReader(bound, bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(reader, resolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramSlashExecutor>()
                    .TryExecuteAsync(botKey, receipt, null, true, canceledCts.Token)
            );
            Assert.Equal(0, reader.Calls);
        }

        // Initial read exception propagates.
        var initialError = new InvalidOperationException("initial read boom");
        await using (
            var provider = BuildOfflineProvider(
                new ThrowingBoundReader(throwOnCall: 1, initialError, bound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA))
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramSlashExecutor>()
                    .TryExecuteAsync(botKey, receipt, null, true)
            );
            Assert.Same(initialError, ex);
        }

        // Dispatch exception propagates.
        var dispatchError = new InvalidOperationException("dispatch boom");
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedBoundReader(bound, bound),
                new ThrowingIdentityResolver(dispatchError)
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramSlashExecutor>()
                    .TryExecuteAsync(botKey, receipt, null, true)
            );
            Assert.Same(dispatchError, ex);
        }

        // Re-read exception propagates.
        var rereadError = new InvalidOperationException("reread boom");
        await using (
            var provider = BuildOfflineProvider(
                new ThrowingBoundReader(throwOnCall: 2, rereadError, bound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA))
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramSlashExecutor>()
                    .TryExecuteAsync(botKey, receipt, null, true)
            );
            Assert.Same(rereadError, ex);
        }

        // Cancellation raised during dispatch propagates.
        using (var midRunCts = new CancellationTokenSource())
        {
            var reader = new ScriptedBoundReader(bound, bound);
            var cancelingResolver = new CancelingIdentityResolver(midRunCts);
            await using var provider = BuildOfflineProvider(reader, cancelingResolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramSlashExecutor>()
                    .TryExecuteAsync(botKey, receipt, null, true, midRunCts.Token)
            );
            Assert.Equal(1, reader.Calls);
        }
    }

    [Fact]
    public async Task TryExecuteAsync_isolates_actor_context_under_concurrent_calls()
    {
        const long senderA = 610001L;
        const long senderB = 610002L;
        var receiptA = CreateReceipt(inboxId, userA, identityA);
        var receiptB = CreateReceipt(otherInboxId, userB, identityB);
        var boundA = CreateBoundMessage(inboxId, senderA, userA, "/stock", 101L);
        var boundB = CreateBoundMessage(otherInboxId, senderB, userB, "/stock", 202L);

        var observedActors =
            new List<(
                Guid ActorUserId,
                bool CanMutate,
                IApplicationActorContext Instance,
                int Tag
            )>();
        var barrier = new Barrier(2);
        var reader = new MapBoundReader(
            new Dictionary<Guid, TelegramInboxBoundMessage>
            {
                [inboxId] = boundA,
                [otherInboxId] = boundB,
            }
        );
        var resolver = new MapIdentityResolver(
            new Dictionary<long, TelegramIdentityLink>
            {
                [senderA] = new(userA, identityA),
                [senderB] = new(userB, identityB),
            }
        );

        await using var provider = BuildOfflineProvider(
            reader,
            resolver,
            services =>
                services.Replace(
                    ServiceDescriptor.Scoped<IInventoryToolAdapter>(
                        sp => new BarrierInventoryToolAdapter(
                            sp.GetRequiredService<IApplicationActorContext>(),
                            barrier,
                            observedActors
                        )
                    )
                )
        );

        var executor = provider.GetRequiredService<TelegramSlashExecutor>();
        var taskA = Task.Run(() =>
            executor.TryExecuteAsync(botKey, receiptA, target: null, inventoryGroupEnabled: true)
        );
        var taskB = Task.Run(() =>
            executor.TryExecuteAsync(botKey, receiptB, target: null, inventoryGroupEnabled: true)
        );

        var results = await Task.WhenAll(taskA, taskB);
        Assert.NotNull(results[0]);
        Assert.NotNull(results[1]);
        Assert.Equal(inboxId, results[0]!.CorrelationId);
        Assert.Equal(InventoryTurnOutcome.StockDetailed, results[0]!.InventoryTurnResult?.Outcome);
        Assert.Equal(11, results[0]!.InventoryTurnResult?.DetailedPage?.TotalRows);
        Assert.Equal(otherInboxId, results[1]!.CorrelationId);
        Assert.Equal(InventoryTurnOutcome.StockDetailed, results[1]!.InventoryTurnResult?.Outcome);
        Assert.Equal(22, results[1]!.InventoryTurnResult?.DetailedPage?.TotalRows);

        Assert.Equal(2, observedActors.Count);
        var observedA = Assert.Single(observedActors, item => item.ActorUserId == userA);
        var observedB = Assert.Single(observedActors, item => item.ActorUserId == userB);
        Assert.Equal(11, observedA.Tag);
        Assert.Equal(22, observedB.Tag);
        Assert.False(observedA.CanMutate);
        Assert.False(observedB.CanMutate);
        Assert.NotSame(observedA.Instance, observedB.Instance);
    }

    private static ServiceProvider BuildOfflineProvider(
        ITelegramInboxBoundReader boundReader,
        ITelegramIdentityResolver identityResolver,
        Action<IServiceCollection>? configure = null
    )
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();
        services.Replace(ServiceDescriptor.Singleton(boundReader));
        services.Replace(ServiceDescriptor.Singleton(identityResolver));
        configure?.Invoke(services);
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static TelegramInboxBindReceipt CreateReceipt(
        Guid inboxId,
        Guid ownerUserId,
        Guid identityId
    ) =>
        new(
            new TelegramInboxLeaseFence(inboxId, leaseToken, 3L, leaseUntil),
            ownerUserId,
            identityId
        );

    private static TelegramInboxBoundMessage CreateBoundMessage(
        Guid correlationId,
        long senderId,
        Guid ownerUserId,
        string? text,
        long messageId,
        long? privateChatId = null
    ) =>
        new(
            new TelegramSlashMessage(
                correlationId,
                senderId,
                privateChatId ?? senderId,
                ownerUserId,
                text
            ),
            messageId
        );

    private sealed class FixedActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class ScopeMarker(List<string> events) : IDisposable
    {
        public Guid Id { get; } = Guid.NewGuid();

        public void Dispose() => events.Add("scope-disposed");
    }

    private sealed class TrackingBoundReader(
        ITelegramInboxBoundReader inner,
        List<string> events,
        List<Guid> markerIds,
        ScopeMarker marker
    ) : ITelegramInboxBoundReader
    {
        public async Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            markerIds.Add(marker.Id);
            events.Add("read-enter");
            var result = await inner.TryReadAsync(botKey, receipt, cancellationToken);
            events.Add("read-exit");
            return result;
        }
    }

    private sealed class TrackingDispatcher(
        ITelegramSlashDispatcher inner,
        List<string> events,
        List<Guid> markerIds,
        ScopeMarker marker,
        IApplicationActorContext actorContext
    ) : ITelegramSlashDispatcher
    {
        public async Task<BrewDaySlashRouteResult?> DispatchAsync(
            TelegramSlashMessage message,
            BrewDayReadTarget? target,
            bool inventoryGroupEnabled,
            CancellationToken cancellationToken = default
        )
        {
            markerIds.Add(marker.Id);
            Assert.Equal(message.VerifiedOwnerUserId, actorContext.UserId);
            Assert.False(actorContext.CanMutateDomain);
            events.Add("dispatch-enter");
            var result = await inner.DispatchAsync(
                message,
                target,
                inventoryGroupEnabled,
                cancellationToken
            );
            events.Add("dispatch-exit");
            return result;
        }
    }

    private sealed class FixedDispatcher(BrewDaySlashRouteResult? result) : ITelegramSlashDispatcher
    {
        public Task<BrewDaySlashRouteResult?> DispatchAsync(
            TelegramSlashMessage message,
            BrewDayReadTarget? target,
            bool inventoryGroupEnabled,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(result);
    }

    private sealed class ScriptedBoundReader(params TelegramInboxBoundMessage?[] results)
        : ITelegramInboxBoundReader
    {
        private int calls;

        public int Calls => this.calls;

        public List<int> Scopes { get; } = [];

        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = Interlocked.Increment(ref this.calls) - 1;
            this.Scopes.Add(index);
            return Task.FromResult(results[Math.Min(index, results.Length - 1)]);
        }
    }

    private sealed class MapBoundReader(IReadOnlyDictionary<Guid, TelegramInboxBoundMessage> map)
        : ITelegramInboxBoundReader
    {
        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(
                map.TryGetValue(receipt.Fence.InboxId, out var bound) ? bound : null
            );
        }
    }

    private sealed class ThrowingBoundReader(
        int throwOnCall,
        Exception exception,
        TelegramInboxBoundMessage fallback
    ) : ITelegramInboxBoundReader
    {
        private int calls;

        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            var call = Interlocked.Increment(ref this.calls);
            if (call == throwOnCall)
            {
                return Task.FromException<TelegramInboxBoundMessage?>(exception);
            }

            return Task.FromResult<TelegramInboxBoundMessage?>(fallback);
        }
    }

    private sealed class ScriptedIdentityResolver(TelegramIdentityLink? result)
        : ITelegramIdentityResolver
    {
        private int calls;

        public int Calls => this.calls;

        public List<int> Scopes { get; } = [];

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = Interlocked.Increment(ref this.calls) - 1;
            this.Scopes.Add(index);
            return Task.FromResult(result);
        }
    }

    private sealed class MapIdentityResolver(IReadOnlyDictionary<long, TelegramIdentityLink> map)
        : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(map.TryGetValue(telegramUserId, out var link) ? link : null);
        }
    }

    private sealed class ThrowingIdentityResolver(Exception exception) : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromException<TelegramIdentityLink?>(exception);
    }

    private sealed class CancelingIdentityResolver(CancellationTokenSource cts)
        : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            cts.Cancel();
            return Task.FromCanceled<TelegramIdentityLink?>(cts.Token);
        }
    }

    private sealed class StubBrewSessionProgressQueries(Guid expectedSessionId)
        : IBrewSessionProgressQueries
    {
        public int Calls { get; private set; }

        public Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
            BrewSessionProgressQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            return Task.FromResult(
                QueryResult<BrewSessionProgress>.Success(
                    new BrewSessionProgress(
                        BrewSessionId: expectedSessionId,
                        BrewPlanId: Guid.NewGuid(),
                        PlanRevisionId: Guid.NewGuid(),
                        SessionName: "Test",
                        FrozenPlanNameSnapshot: "Plan",
                        Status: "InProgress",
                        SessionConcurrencyVersion: 1L,
                        StartedAt: leaseUntil.AddMinutes(-10),
                        AsOf: leaseUntil,
                        TotalStepCount: 3,
                        CompletedStepCount: 1,
                        ActiveStepCount: 1,
                        PendingStepCount: 1,
                        SkippedStepCount: 0,
                        CancelledStepCount: 0,
                        CurrentSteps: [],
                        NextSteps: [],
                        Steps: []
                    )
                )
            );
        }
    }

    private sealed class BarrierInventoryToolAdapter(
        IApplicationActorContext actorContext,
        Barrier barrier,
        List<(
            Guid ActorUserId,
            bool CanMutate,
            IApplicationActorContext Instance,
            int Tag
        )> observed
    ) : IInventoryToolAdapter
    {
        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        )
        {
            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(10), cancellationToken));
            var tag = actorContext.UserId == userA ? 11 : 22;
            lock (observed)
            {
                observed.Add(
                    (actorContext.UserId, actorContext.CanMutateDomain, actorContext, tag)
                );
            }

            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(
                        Items: [],
                        Query: query,
                        TotalRows: tag,
                        HasMore: false
                    )
                )
            );
        }

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Unexpected ListPackageHistoryAsync call.");

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Mutation must never be called.");
    }

    private sealed class StubSessionReminderReadQueries(Guid expectedSessionId)
        : ISessionReminderReadQueries
    {
        public int Calls { get; private set; }

        public Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
            SessionRemindersQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            return Task.FromResult(
                QueryResult<SessionRemindersPage>.Success(
                    new SessionRemindersPage(
                        BrewSessionId: expectedSessionId,
                        BrewPlanId: Guid.NewGuid(),
                        PlanRevisionId: Guid.NewGuid(),
                        AsOfUtc: leaseUntil,
                        TotalCount: 0,
                        Offset: query.Offset,
                        Limit: query.Limit,
                        Items: []
                    )
                )
            );
        }
    }

    private sealed class StubInventoryToolAdapter : IInventoryToolAdapter
    {
        public int GetDetailedCalls { get; private set; }

        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.GetDetailedCalls++;
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    new InventoryDetailedPage(Items: [], Query: query, TotalRows: 0, HasMore: false)
                )
            );
        }

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Unexpected ListPackageHistoryAsync call.");

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Mutation must never be called.");
    }
}
