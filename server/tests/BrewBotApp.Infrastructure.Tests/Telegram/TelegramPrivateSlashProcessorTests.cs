using System.Reflection;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramPrivateSlashProcessorTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 770001L;
    private const long telegramMessageId = 91001L;
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_process_test;Username=unused";

    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid identityA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid inboxId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid otherInboxId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid leaseToken = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid otherLeaseToken = Guid.Parse(
        "88888888-8888-8888-8888-888888888888"
    );
    private static readonly Guid messageId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid conversationId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
    );
    private static readonly TimeSpan leaseDuration = TimeSpan.FromMinutes(2);
    private static readonly DateTimeOffset leaseUntil = new(2026, 12, 30, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddTelegramSlashReads_registers_internal_singleton_processor_and_scoped_append_repository()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();

        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(IInventoryTextTurnModel)
        );
        Assert.False(typeof(TelegramPrivateSlashProcessor).IsPublic);

        var ctor = Assert.Single(
            typeof(TelegramPrivateSlashProcessor).GetConstructors(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            )
        );
        Assert.Equal(
            [typeof(IServiceScopeFactory), typeof(TelegramSlashExecutor)],
            ctor.GetParameters().Select(p => p.ParameterType).ToArray()
        );

        var method = typeof(TelegramPrivateSlashProcessor).GetMethod(
            nameof(TelegramPrivateSlashProcessor.TryProcessAsync),
            BindingFlags.Public | BindingFlags.Instance
        );
        Assert.NotNull(method);
        Assert.Equal(
            [
                typeof(string),
                typeof(Guid),
                typeof(TimeSpan),
                typeof(BrewDayReadTarget),
                typeof(bool),
                typeof(CancellationToken),
            ],
            method.GetParameters().Select(p => p.ParameterType).ToArray()
        );
        Assert.Equal(typeof(Task<BrewDaySlashRouteResult?>), method.ReturnType);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        var p1 = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var p2 = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        Assert.Same(p1, p2);

        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();
        var repo1 =
            scope1.ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>();
        var repo2 =
            scope2.ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>();
        Assert.IsType<TelegramConversationAppendRepository>(repo1);
        Assert.NotSame(repo1, repo2);
    }

    [Fact]
    public async Task TryProcessAsync_validates_arguments_before_creating_scopes()
    {
        var claim = new ScriptedClaimRepo(CreateClaimFence());
        var bind = new ScriptedBindRepo(CreateBindReceipt());
        var append = new ScriptedAppendRepo(
            new TelegramConversationAppendReceipt(
                messageId,
                conversationId,
                TelegramConversationAppendDisposition.Inserted
            )
        );
        var bound = CreateBoundMessage("/status");
        var reader = new ScriptedBoundReader(bound, bound);
        var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
        var events = new List<string>();

        await using var provider = BuildOfflineProvider(
            claim,
            bind,
            append,
            reader,
            resolver,
            services => services.AddScoped(_ => new ScopeMarker(events))
        );
        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();

        foreach (var badBotKey in new[] { "", " ", " bot", "bot ", "bot\0x" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                processor.TryProcessAsync(badBotKey, inboxId, leaseDuration, null, true)
            );
        }

        await Assert.ThrowsAsync<ArgumentException>(() =>
            processor.TryProcessAsync(botKey, Guid.Empty, leaseDuration, null, true)
        );

        foreach (
            var badLease in new[]
            {
                TimeSpan.Zero,
                TimeSpan.FromSeconds(-1),
                TimeSpan.FromTicks(TelegramInboxLockedRow.PostgresMicrosecondTicks - 1),
            }
        )
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                processor.TryProcessAsync(botKey, inboxId, badLease, null, true)
            );
        }

        Assert.Equal(0, claim.Calls);
        Assert.Equal(0, bind.Calls);
        Assert.Equal(0, append.Calls);
        Assert.Equal(0, reader.Calls);
        Assert.Equal(0, resolver.Calls);
        Assert.Empty(events);
    }

    [Theory]
    [InlineData(
        nameof(TelegramConversationAppendDisposition.Inserted),
        "/status",
        BrewDaySlashRouteOutcome.BrewDayRead
    )]
    [InlineData(
        nameof(TelegramConversationAppendDisposition.SameInbox),
        "/status",
        BrewDaySlashRouteOutcome.BrewDayRead
    )]
    [InlineData(
        nameof(TelegramConversationAppendDisposition.Inserted),
        "show my stock",
        BrewDaySlashRouteOutcome.NotACommand
    )]
    public async Task TryProcessAsync_runs_claim_bind_append_and_executor_across_six_distinct_disposed_scopes(
        string dispositionName,
        string text,
        BrewDaySlashRouteOutcome expectedOutcome
    )
    {
        var disposition = Enum.Parse<TelegramConversationAppendDisposition>(dispositionName);
        var claimFence = CreateClaimFence(version: 2L);
        var bindReceipt = CreateBindReceipt(version: 3L);
        var appendReceipt = new TelegramConversationAppendReceipt(
            messageId,
            conversationId,
            disposition
        );
        var bound = CreateBoundMessage(text);
        var claim = new ScriptedClaimRepo(claimFence);
        var bind = new ScriptedBindRepo(bindReceipt);
        var append = new ScriptedAppendRepo(appendReceipt);
        var reader = new ScriptedBoundReader(bound, bound);
        var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
        var events = new List<string>();
        var markerIds = new List<Guid>();
        var modelResolved = false;

        await using var provider = BuildOfflineProvider(
            claim,
            bind,
            append,
            reader,
            resolver,
            services =>
            {
                services.AddScoped<IInventoryTextTurnModel>(_ =>
                {
                    modelResolved = true;
                    throw new InvalidOperationException("DI model must never be resolved.");
                });
                services.AddScoped(_ => new ScopeMarker(events));
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramInboxClaimRepository>(
                        sp => new TrackingClaimRepo(
                            claim,
                            events,
                            markerIds,
                            sp.GetRequiredService<ScopeMarker>()
                        )
                    )
                );
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramInboxBindRepository>(
                        sp => new TrackingBindRepo(
                            bind,
                            events,
                            markerIds,
                            sp.GetRequiredService<ScopeMarker>()
                        )
                    )
                );
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramConversationAppendRepository>(
                        sp => new TrackingAppendRepo(
                            append,
                            events,
                            markerIds,
                            sp.GetRequiredService<ScopeMarker>()
                        )
                    )
                );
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
                            sp.GetRequiredService<Application.Common.Identity.IApplicationActorContext>(),
                            sp.GetRequiredService<IBrewDaySlashRouter>()
                        ),
                        events,
                        markerIds,
                        sp.GetRequiredService<ScopeMarker>()
                    ))
                );
            }
        );

        var result = await provider
            .GetRequiredService<TelegramPrivateSlashProcessor>()
            .TryProcessAsync(
                botKey,
                inboxId,
                leaseDuration,
                target: null,
                inventoryGroupEnabled: true
            );

        Assert.NotNull(result);
        Assert.Equal(expectedOutcome, result.Outcome);
        Assert.Equal(inboxId, result.CorrelationId);
        if (expectedOutcome == BrewDaySlashRouteOutcome.BrewDayRead)
        {
            Assert.Equal(
                BrewDayReadOutcome.SessionSelectionRequired,
                result.BrewDayReadResult?.Outcome
            );
        }

        Assert.False(modelResolved);
        Assert.Equal(1, claim.Calls);
        Assert.Equal(1, bind.Calls);
        Assert.Same(claimFence, bind.LastFence);
        Assert.Equal(1, append.Calls);
        Assert.Same(bindReceipt, append.LastReceipt);
        Assert.Equal(2, reader.Calls);
        Assert.All(reader.Receipts, r => Assert.Same(bindReceipt, r));
        Assert.Equal(6, markerIds.Distinct().Count());
        Assert.Equal(
            [
                "claim-enter",
                "claim-exit",
                "scope-disposed",
                "bind-enter",
                "bind-exit",
                "scope-disposed",
                "append-enter",
                "append-exit",
                "scope-disposed",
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
    public async Task TryProcessAsync_short_circuits_on_null_or_malformed_stage_outputs()
    {
        var validClaim = CreateClaimFence(version: 2L);
        var validBind = CreateBindReceipt(version: 3L);
        var validAppend = new TelegramConversationAppendReceipt(
            messageId,
            conversationId,
            TelegramConversationAppendDisposition.Inserted
        );

        var claimCases = new TelegramInboxLeaseFence?[]
        {
            null,
            validClaim with
            {
                InboxId = otherInboxId,
            },
            validClaim with
            {
                LeaseToken = Guid.Empty,
            },
            validClaim with
            {
                ConcurrencyVersion = 0L,
            },
            validClaim with
            {
                LeaseUntil = leaseUntil.ToOffset(TimeSpan.FromHours(1)),
            },
        };

        foreach (var badClaim in claimCases)
        {
            var claim = new ScriptedClaimRepo(badClaim);
            var bind = new ScriptedBindRepo(validBind);
            var append = new ScriptedAppendRepo(validAppend);
            var reader = new ScriptedBoundReader(CreateBoundMessage("/status"));
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            Assert.Null(
                await provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(0, bind.Calls);
            Assert.Equal(0, append.Calls);
            Assert.Equal(0, reader.Calls);
            Assert.Equal(0, resolver.Calls);
        }

        var bindCases = new TelegramInboxBindReceipt?[]
        {
            null,
            validBind with
            {
                Fence = validClaim with { InboxId = otherInboxId, ConcurrencyVersion = 3L },
            },
            validBind with
            {
                Fence = validClaim with { LeaseToken = otherLeaseToken, ConcurrencyVersion = 3L },
            },
            validBind with
            {
                Fence = validClaim with { ConcurrencyVersion = 2L },
            },
            validBind with
            {
                Fence = validClaim with { ConcurrencyVersion = 1L },
            },
            validBind with
            {
                Fence = validClaim with
                {
                    ConcurrencyVersion = 3L,
                    LeaseUntil = leaseUntil.AddMinutes(1),
                },
            },
            validBind with
            {
                Fence = validClaim with
                {
                    ConcurrencyVersion = 3L,
                    LeaseUntil = leaseUntil.ToOffset(TimeSpan.FromHours(2)),
                },
            },
            validBind with
            {
                VerifiedOwnerUserId = Guid.Empty,
            },
            validBind with
            {
                IdentityId = Guid.Empty,
            },
        };

        foreach (var badBind in bindCases)
        {
            var claim = new ScriptedClaimRepo(validClaim);
            var bind = new ScriptedBindRepo(badBind);
            var append = new ScriptedAppendRepo(validAppend);
            var reader = new ScriptedBoundReader(CreateBoundMessage("/status"));
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            Assert.Null(
                await provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(1, bind.Calls);
            Assert.Equal(0, append.Calls);
            Assert.Equal(0, reader.Calls);
            Assert.Equal(0, resolver.Calls);
        }

        var appendCases = new TelegramConversationAppendReceipt?[]
        {
            null,
            validAppend with
            {
                Disposition = TelegramConversationAppendDisposition.DuplicateUpdate,
            },
            validAppend with
            {
                Disposition = (TelegramConversationAppendDisposition)0,
            },
            validAppend with
            {
                Disposition = (TelegramConversationAppendDisposition)99,
            },
            validAppend with
            {
                MessageId = Guid.Empty,
            },
            validAppend with
            {
                ConversationId = Guid.Empty,
            },
            new TelegramConversationAppendReceipt(
                Guid.Empty,
                conversationId,
                TelegramConversationAppendDisposition.SameInbox
            ),
            new TelegramConversationAppendReceipt(
                messageId,
                Guid.Empty,
                TelegramConversationAppendDisposition.SameInbox
            ),
        };

        foreach (var badAppend in appendCases)
        {
            var claim = new ScriptedClaimRepo(validClaim);
            var bind = new ScriptedBindRepo(validBind);
            var append = new ScriptedAppendRepo(badAppend);
            var reader = new ScriptedBoundReader(CreateBoundMessage("/status"));
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            Assert.Null(
                await provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(1, bind.Calls);
            Assert.Equal(1, append.Calls);
            Assert.Equal(0, reader.Calls);
            Assert.Equal(0, resolver.Calls);
        }
    }

    [Fact]
    public async Task TryProcessAsync_observes_cancellation_and_propagates_errors_between_stages()
    {
        var validClaim = CreateClaimFence(version: 2L);
        var validBind = CreateBindReceipt(version: 3L);
        var validAppend = new TelegramConversationAppendReceipt(
            messageId,
            conversationId,
            TelegramConversationAppendDisposition.Inserted
        );
        var bound = CreateBoundMessage("/status");

        // Pre-canceled token stops before opening any scope.
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            var claim = new ScriptedClaimRepo(validClaim);
            var bind = new ScriptedBindRepo(validBind);
            var append = new ScriptedAppendRepo(validAppend);
            var reader = new ScriptedBoundReader(bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true, cts.Token)
            );
            Assert.Equal(0, claim.Calls);
            Assert.Equal(0, bind.Calls);
            Assert.Equal(0, append.Calls);
            Assert.Equal(0, reader.Calls);
        }

        // Canceled during claim stops before bind.
        using (var cts = new CancellationTokenSource())
        {
            var claim = new ScriptedClaimRepo(validClaim, onCall: cts.Cancel);
            var bind = new ScriptedBindRepo(validBind);
            var append = new ScriptedAppendRepo(validAppend);
            var reader = new ScriptedBoundReader(bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true, cts.Token)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(0, bind.Calls);
            Assert.Equal(0, append.Calls);
            Assert.Equal(0, reader.Calls);
        }

        // Canceled during bind stops before append.
        using (var cts = new CancellationTokenSource())
        {
            var claim = new ScriptedClaimRepo(validClaim);
            var bind = new ScriptedBindRepo(validBind, onCall: cts.Cancel);
            var append = new ScriptedAppendRepo(validAppend);
            var reader = new ScriptedBoundReader(bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true, cts.Token)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(1, bind.Calls);
            Assert.Equal(0, append.Calls);
            Assert.Equal(0, reader.Calls);
        }

        // Canceled during append stops before executor.
        using (var cts = new CancellationTokenSource())
        {
            var claim = new ScriptedClaimRepo(validClaim);
            var bind = new ScriptedBindRepo(validBind);
            var append = new ScriptedAppendRepo(validAppend, onCall: cts.Cancel);
            var reader = new ScriptedBoundReader(bound);
            var resolver = new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA));
            await using var provider = BuildOfflineProvider(claim, bind, append, reader, resolver);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true, cts.Token)
            );
            Assert.Equal(1, claim.Calls);
            Assert.Equal(1, bind.Calls);
            Assert.Equal(1, append.Calls);
            Assert.Equal(0, reader.Calls);
        }

        // Errors propagate from claim, bind, and append without running downstream steps.
        var claimErr = new InvalidOperationException("claim boom");
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedClaimRepo(validClaim, throwException: claimErr),
                new ScriptedBindRepo(validBind),
                new ScriptedAppendRepo(validAppend),
                new ScriptedBoundReader(bound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA))
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Same(claimErr, ex);
        }

        var bindErr = new InvalidOperationException("bind boom");
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedClaimRepo(validClaim),
                new ScriptedBindRepo(validBind, throwException: bindErr),
                new ScriptedAppendRepo(validAppend),
                new ScriptedBoundReader(bound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA))
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Same(bindErr, ex);
        }

        var appendErr = new InvalidOperationException("append boom");
        await using (
            var provider = BuildOfflineProvider(
                new ScriptedClaimRepo(validClaim),
                new ScriptedBindRepo(validBind),
                new ScriptedAppendRepo(validAppend, throwException: appendErr),
                new ScriptedBoundReader(bound),
                new ScriptedIdentityResolver(new TelegramIdentityLink(userA, identityA))
            )
        )
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateSlashProcessor>()
                    .TryProcessAsync(botKey, inboxId, leaseDuration, null, true)
            );
            Assert.Same(appendErr, ex);
        }
    }

    private static ServiceProvider BuildOfflineProvider(
        ITelegramInboxClaimRepository claimRepo,
        ITelegramInboxBindRepository bindRepo,
        ITelegramConversationAppendRepository appendRepo,
        ITelegramInboxBoundReader boundReader,
        ITelegramIdentityResolver identityResolver,
        Action<IServiceCollection>? configure = null
    )
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();
        services.Replace(ServiceDescriptor.Singleton(claimRepo));
        services.Replace(ServiceDescriptor.Singleton(bindRepo));
        services.Replace(ServiceDescriptor.Singleton(appendRepo));
        services.Replace(ServiceDescriptor.Singleton(boundReader));
        services.Replace(ServiceDescriptor.Singleton(identityResolver));
        configure?.Invoke(services);
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private static TelegramInboxLeaseFence CreateClaimFence(long version = 2L) =>
        new(inboxId, leaseToken, version, leaseUntil);

    private static TelegramInboxBindReceipt CreateBindReceipt(long version = 3L) =>
        new(CreateClaimFence(version), userA, identityA);

    private static TelegramInboxBoundMessage CreateBoundMessage(string text) =>
        new(
            new TelegramSlashMessage(inboxId, senderUserId, senderUserId, userA, text),
            telegramMessageId
        );

    private sealed class ScopeMarker(List<string> events) : IDisposable
    {
        public Guid Id { get; } = Guid.NewGuid();

        public void Dispose() => events.Add("scope-disposed");
    }

    private sealed class ScriptedClaimRepo(
        TelegramInboxLeaseFence? result,
        Action? onCall = null,
        Exception? throwException = null
    ) : ITelegramInboxClaimRepository
    {
        public int Calls { get; private set; }

        public Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            onCall?.Invoke();
            if (throwException is not null)
            {
                return Task.FromException<TelegramInboxLeaseFence?>(throwException);
            }

            return Task.FromResult(result);
        }
    }

    private sealed class ScriptedBindRepo(
        TelegramInboxBindReceipt? result,
        Action? onCall = null,
        Exception? throwException = null
    ) : ITelegramInboxBindRepository
    {
        public int Calls { get; private set; }

        public TelegramInboxLeaseFence? LastFence { get; private set; }

        public Task<TelegramInboxBindReceipt?> TryBindAsync(
            string botKey,
            TelegramInboxLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastFence = fence;
            onCall?.Invoke();
            if (throwException is not null)
            {
                return Task.FromException<TelegramInboxBindReceipt?>(throwException);
            }

            return Task.FromResult(result);
        }
    }

    private sealed class ScriptedAppendRepo(
        TelegramConversationAppendReceipt? result,
        Action? onCall = null,
        Exception? throwException = null
    ) : ITelegramConversationAppendRepository
    {
        public int Calls { get; private set; }

        public TelegramInboxBindReceipt? LastReceipt { get; private set; }

        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException("Explicit conversation append must not be called.");

        public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastReceipt = receipt;
            onCall?.Invoke();
            if (throwException is not null)
            {
                return Task.FromException<TelegramConversationAppendReceipt?>(throwException);
            }

            return Task.FromResult(result);
        }
    }

    private sealed class ScriptedBoundReader(params TelegramInboxBoundMessage?[] responses)
        : ITelegramInboxBoundReader
    {
        private int index;

        public int Calls { get; private set; }

        public List<TelegramInboxBindReceipt> Receipts { get; } = [];

        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.Receipts.Add(receipt);
            var response = this.index < responses.Length ? responses[this.index] : responses[^1];
            this.index++;
            return Task.FromResult(response);
        }
    }

    private sealed class ScriptedIdentityResolver(TelegramIdentityLink? result)
        : ITelegramIdentityResolver
    {
        public int Calls { get; private set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class TrackingClaimRepo(
        ITelegramInboxClaimRepository inner,
        List<string> events,
        List<Guid> markerIds,
        ScopeMarker marker
    ) : ITelegramInboxClaimRepository
    {
        public async Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            markerIds.Add(marker.Id);
            events.Add("claim-enter");
            var result = await inner.TryClaimAsync(
                botKey,
                inboxId,
                leaseDuration,
                cancellationToken
            );
            events.Add("claim-exit");
            return result;
        }
    }

    private sealed class TrackingBindRepo(
        ITelegramInboxBindRepository inner,
        List<string> events,
        List<Guid> markerIds,
        ScopeMarker marker
    ) : ITelegramInboxBindRepository
    {
        public async Task<TelegramInboxBindReceipt?> TryBindAsync(
            string botKey,
            TelegramInboxLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            markerIds.Add(marker.Id);
            events.Add("bind-enter");
            var result = await inner.TryBindAsync(botKey, fence, cancellationToken);
            events.Add("bind-exit");
            return result;
        }
    }

    private sealed class TrackingAppendRepo(
        ITelegramConversationAppendRepository inner,
        List<string> events,
        List<Guid> markerIds,
        ScopeMarker marker
    ) : ITelegramConversationAppendRepository
    {
        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => inner.TryAppendAsync(botKey, receipt, conversationId, cancellationToken);

        public async Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            markerIds.Add(marker.Id);
            events.Add("append-enter");
            var result = await inner.TryAppendPrivateAsync(botKey, receipt, cancellationToken);
            events.Add("append-exit");
            return result;
        }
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
        ScopeMarker marker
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
}
