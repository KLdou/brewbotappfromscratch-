using System.Globalization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramReceiptMutationTests
{
    private const string defaultBotKey = "primary-bot";
    private const long defaultSenderId = 9_200_000_001L;
    private const long defaultUpdateId = 82_001L;
    private const long defaultMessageId = 9_001L;
    private const string defaultText = "получил 2 кг солода пилснер";
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 11, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('b', 64);

    [Fact]
    public void FormatIdempotencyKey_returns_deterministic_lowercase_n_format()
    {
        var inboxId = Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");

        var key = TelegramReceiptMutationPolicy.FormatIdempotencyKey(inboxId);

        Assert.Equal("telegram-receipt:0f1e2d3c4b5a69788796a5b4c3d2e1f0", key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(defaultBotKey)]
    public void Valid_fence_matches_mutation_request_recheck_lookup_and_primary_entry(
        string? verifiedBotKey
    )
    {
        var (ownerId, inboxId, _, bound, fence, identity, lookup) = CreateValidFixture(
            verifiedBotKey
        );
        var key = $"telegram-receipt:{inboxId:N}";

        Assert.True(TelegramReceiptMutationPolicy.HasValidMutationConfiguration(fence));
        Assert.True(TelegramReceiptMutationPolicy.MatchesMutationRequest(fence, ownerId, key));
        Assert.True(
            TelegramReceiptMutationPolicy.MatchesRecheckedMutation(fence, bound, ownerId, key)
        );
        Assert.True(fence.MatchesRequestedLookup(ownerId, ownerId, lookup));
        Assert.True(
            TelegramReceiptMutationPolicy.MatchesPrimaryJournalEntry(
                fence,
                ownerId,
                ownerId,
                ownerId,
                defaultBotKey,
                defaultSenderId.ToString(CultureInfo.InvariantCulture),
                null,
                defaultUpdateId,
                defaultMessageId,
                inboxId
            )
        );
        Assert.Equal(identity, fence.ToExpectedIdentity());
    }

    [Theory]
    [InlineData("null_fence")]
    [InlineData("blank_bot_key")]
    [InlineData("padded_bot_key")]
    [InlineData("nul_bot_key")]
    [InlineData("non_utc_deadline")]
    [InlineData("zero_update")]
    [InlineData("negative_update")]
    [InlineData("zero_message")]
    [InlineData("group_chat")]
    [InlineData("owner_mismatch")]
    [InlineData("correlation_mismatch")]
    [InlineData("wrong_verified_bot_key")]
    [InlineData("slash_text")]
    [InlineData("nul_text")]
    public void Invalid_fence_fails_mutation_configuration_and_predicates(string caseName)
    {
        var (ownerId, inboxId, _, _, fence, _, lookup) = CreateValidFixture();
        var badFence = MutateFence(fence, caseName);
        var key = $"telegram-receipt:{inboxId:N}";

        Assert.False(TelegramReceiptMutationPolicy.HasValidMutationConfiguration(badFence));
        Assert.False(TelegramReceiptMutationPolicy.MatchesMutationRequest(badFence, ownerId, key));
        Assert.False(
            TelegramReceiptMutationPolicy.MatchesRecheckedMutation(
                badFence,
                fence.OriginalBoundMessage,
                ownerId,
                key
            )
        );
        Assert.False(
            TelegramReceiptMutationPolicy.MatchesPrimaryJournalEntry(
                badFence,
                ownerId,
                ownerId,
                ownerId,
                defaultBotKey,
                defaultSenderId.ToString(CultureInfo.InvariantCulture),
                null,
                defaultUpdateId,
                defaultMessageId,
                inboxId
            )
        );
        if (badFence is not null)
        {
            Assert.False(badFence.MatchesRequestedLookup(ownerId, ownerId, lookup));
        }
    }

    [Theory]
    [InlineData("empty_owner")]
    [InlineData("foreign_owner")]
    [InlineData("null_key")]
    [InlineData("custom_key")]
    [InlineData("hyphenated_guid_key")]
    [InlineData("uppercase_guid_key")]
    [InlineData("trailing_space_key")]
    [InlineData("other_inbox_key")]
    public void MatchesMutationRequest_rejects_mismatched_owner_or_key(string caseName)
    {
        var (ownerId, inboxId, _, bound, fence, _, _) = CreateValidFixture();
        var targetOwner = caseName switch
        {
            "empty_owner" => Guid.Empty,
            "foreign_owner" => Guid.NewGuid(),
            _ => ownerId,
        };
        var targetKey = caseName switch
        {
            "null_key" => null,
            "custom_key" => "tg-rcpt-1",
            "hyphenated_guid_key" => $"telegram-receipt:{inboxId:D}",
            "uppercase_guid_key" => $"telegram-receipt:{inboxId.ToString("N").ToUpperInvariant()}",
            "trailing_space_key" => $"telegram-receipt:{inboxId:N} ",
            "other_inbox_key" => $"telegram-receipt:{Guid.NewGuid():N}",
            _ => $"telegram-receipt:{inboxId:N}",
        };

        Assert.False(
            TelegramReceiptMutationPolicy.MatchesMutationRequest(fence, targetOwner, targetKey)
        );
        Assert.False(
            TelegramReceiptMutationPolicy.MatchesRecheckedMutation(
                fence,
                bound,
                targetOwner,
                targetKey
            )
        );
    }

    [Theory]
    [InlineData("null_rechecked")]
    [InlineData("changed_text")]
    [InlineData("changed_owner")]
    [InlineData("changed_update")]
    [InlineData("changed_message")]
    [InlineData("changed_sender")]
    [InlineData("changed_chat")]
    [InlineData("changed_correlation")]
    [InlineData("changed_bot_key")]
    [InlineData("slash_text")]
    public void MatchesRecheckedMutation_rejects_drift(string caseName)
    {
        var (ownerId, inboxId, _, bound, fence, _, _) = CreateValidFixture();
        var key = $"telegram-receipt:{inboxId:N}";
        TelegramInboxBoundMessage? rechecked = caseName switch
        {
            "null_rechecked" => null,
            "changed_text" => bound with { Message = bound.Message with { Text = "другой текст" } },
            "changed_owner" => bound with
            {
                Message = bound.Message with { VerifiedOwnerUserId = Guid.NewGuid() },
            },
            "changed_update" => bound with { UpdateId = defaultUpdateId + 1L },
            "changed_message" => bound with { TelegramMessageId = defaultMessageId + 1L },
            "changed_sender" => bound with
            {
                Message = bound.Message with { SenderTelegramUserId = defaultSenderId + 1L },
            },
            "changed_chat" => bound with
            {
                Message = bound.Message with { PrivateChatId = defaultSenderId + 1L },
            },
            "changed_correlation" => bound with
            {
                Message = bound.Message with { CorrelationId = Guid.NewGuid() },
            },
            "changed_bot_key" => bound with
            {
                Message = bound.Message with { VerifiedBotKey = defaultBotKey },
            },
            "slash_text" => bound with { Message = bound.Message with { Text = "/status" } },
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };

        Assert.False(
            TelegramReceiptMutationPolicy.MatchesRecheckedMutation(fence, rechecked, ownerId, key)
        );
    }

    [Theory]
    [InlineData("foreign_actor")]
    [InlineData("empty_actor")]
    [InlineData("owner_actor_mismatch")]
    [InlineData("row_user_mismatch")]
    [InlineData("bot_mismatch")]
    [InlineData("bot_case_mismatch")]
    [InlineData("null_bot")]
    [InlineData("chat_mismatch")]
    [InlineData("chat_plus_prefix")]
    [InlineData("chat_leading_zero")]
    [InlineData("null_chat")]
    [InlineData("non_null_thread")]
    [InlineData("empty_thread")]
    [InlineData("alias_primary_update")]
    [InlineData("zero_primary_update")]
    [InlineData("message_mismatch")]
    [InlineData("correlation_mismatch")]
    [InlineData("empty_correlation")]
    public void MatchesPrimaryJournalEntry_requires_exact_original_primary_identity(string caseName)
    {
        var (ownerId, inboxId, _, _, fence, _, _) = CreateValidFixture();
        var chatKey = defaultSenderId.ToString(CultureInfo.InvariantCulture);

        var matched = TelegramReceiptMutationPolicy.MatchesPrimaryJournalEntry(
            fence,
            ownerUserId: caseName == "owner_actor_mismatch" ? Guid.NewGuid() : ownerId,
            actorId: caseName switch
            {
                "foreign_actor" => Guid.NewGuid(),
                "empty_actor" => Guid.Empty,
                _ => ownerId,
            },
            rowUserId: caseName == "row_user_mismatch" ? Guid.NewGuid() : ownerId,
            rowBotKey: caseName switch
            {
                "bot_mismatch" => "other-bot",
                "bot_case_mismatch" => "Primary-Bot",
                "null_bot" => null!,
                _ => defaultBotKey,
            },
            rowChatKey: caseName switch
            {
                "chat_mismatch" => "123456",
                "chat_plus_prefix" => "+" + chatKey,
                "chat_leading_zero" => "0" + chatKey,
                "null_chat" => null!,
                _ => chatKey,
            },
            rowThreadKey: caseName switch
            {
                "non_null_thread" => "topic-1",
                "empty_thread" => "",
                _ => null,
            },
            rowPrimaryUpdateId: caseName switch
            {
                "alias_primary_update" => defaultUpdateId + 1L,
                "zero_primary_update" => 0L,
                _ => defaultUpdateId,
            },
            rowTelegramMessageId: caseName == "message_mismatch"
                ? defaultMessageId + 1L
                : defaultMessageId,
            rowCorrelationId: caseName switch
            {
                "correlation_mismatch" => Guid.NewGuid(),
                "empty_correlation" => Guid.Empty,
                _ => inboxId,
            }
        );

        Assert.False(matched);
    }

    [Theory]
    [InlineData(null, "Pilsner", "Malt", "Pilsner")]
    [InlineData("Malt", "pilsner", "Malt", "PILSNER")]
    [InlineData("malt", "Pilsner Malt", "Malt", "pilsner malt")]
    public void TryValidateCanonicalCatalog_accepts_matching_catalog(
        string? requestedKind,
        string originalName,
        string catalogKind,
        string catalogName
    )
    {
        var ok = TelegramReceiptMutationPolicy.TryValidateCanonicalCatalog(
            Guid.NewGuid(),
            requestedKind,
            originalName,
            catalogKind,
            catalogName,
            out _,
            out _,
            out var resolvedKind
        );

        Assert.True(ok);
        Assert.Equal(catalogKind, resolvedKind);
    }

    [Theory]
    [InlineData("null_id", CommandFailureKind.NotFound, "CanonicalIngredientId")]
    [InlineData("empty_id", CommandFailureKind.NotFound, "CanonicalIngredientId")]
    [InlineData("missing_catalog_kind", CommandFailureKind.NotFound, "CanonicalIngredientId")]
    [InlineData("missing_catalog_name", CommandFailureKind.NotFound, "CanonicalIngredientId")]
    [InlineData("changed_kind", CommandFailureKind.Conflict, "IngredientKind")]
    [InlineData("blank_requested_kind", CommandFailureKind.Conflict, "IngredientKind")]
    [InlineData("mismatched_name", CommandFailureKind.Conflict, "OriginalName")]
    [InlineData("blank_original_name", CommandFailureKind.Conflict, "OriginalName")]
    public void TryValidateCanonicalCatalog_rejects_missing_or_changed_catalog(
        string caseName,
        CommandFailureKind expectedKind,
        string expectedField
    )
    {
        Guid? canonicalId = caseName switch
        {
            "null_id" => null,
            "empty_id" => Guid.Empty,
            _ => Guid.NewGuid(),
        };
        string? requestedKind = caseName switch
        {
            "changed_kind" => "Hop",
            "blank_requested_kind" => "   ",
            _ => "Malt",
        };
        var originalName = caseName switch
        {
            "mismatched_name" => "Munich",
            "blank_original_name" => "   ",
            _ => "Pilsner",
        };
        string? catalogKind = caseName == "missing_catalog_kind" ? null : "Malt";
        string? catalogName = caseName == "missing_catalog_name" ? null : "Pilsner";

        var ok = TelegramReceiptMutationPolicy.TryValidateCanonicalCatalog(
            canonicalId,
            requestedKind,
            originalName,
            catalogKind,
            catalogName,
            out var failureKind,
            out var failureField,
            out var resolvedKind
        );

        Assert.False(ok);
        Assert.Equal(expectedKind, failureKind);
        Assert.Equal(expectedField, failureField);
        Assert.Null(resolvedKind);
    }

    [Theory]
    [InlineData("null_fence")]
    [InlineData("slash_text")]
    [InlineData("wrong_bot")]
    [InlineData("non_null_thread")]
    [InlineData("other_update")]
    [InlineData("other_message")]
    [InlineData("other_chat")]
    [InlineData("foreign_actor")]
    public async Task Primary_fenced_store_rejects_lookup_and_prepare_before_creating_scope(
        string caseName
    )
    {
        var (ownerId, _, _, _, fence, identity, lookup) = CreateValidFixture();
        var scopeFactory = new ThrowingScopeFactory();
        var actor = new FixedActorContext(
            caseName == "foreign_actor" ? Guid.NewGuid() : ownerId,
            canMutateDomain: true
        );
        var usedFence = caseName switch
        {
            "null_fence" => null!,
            "slash_text" => MutateFence(fence, "slash_text")!,
            "wrong_bot" => MutateFence(fence, "blank_bot_key")!,
            _ => fence,
        };
        var usedLookup = caseName switch
        {
            "non_null_thread" => lookup with
            {
                Route = lookup.Route with { ThreadKey = "topic-9" },
            },
            "other_update" => lookup with { UpdateId = defaultUpdateId + 1L },
            "other_message" => lookup with { TelegramMessageId = defaultMessageId + 1L },
            "other_chat" => lookup with { Route = lookup.Route with { ChatKey = "999999" } },
            _ => lookup,
        };
        var usedIdentity = caseName switch
        {
            "non_null_thread" => identity with
            {
                Route = identity.Route with { ThreadKey = "topic-9" },
            },
            "other_update" => identity with { UpdateId = defaultUpdateId + 1L },
            "other_message" => identity with { TelegramMessageId = defaultMessageId + 1L },
            "other_chat" => identity with { Route = identity.Route with { ChatKey = "999999" } },
            _ => identity,
        };

        var store = InventoryReceiptRecoveryStore.CreateTelegramPrimaryFenced(
            actor,
            scopeFactory,
            TimeProvider.System,
            usedFence
        );

        var lookupResult = await store.TryGetByIdentityAsync(actor.UserId, usedLookup);
        var prepareResult = await store.PrepareOrGetAsync(
            actor.UserId,
            usedIdentity,
            new InventoryReceiptArguments("Pilsner", 2m, "kg"),
            "tg-primary-test"
        );

        Assert.Equal(ReceiptJournalLookupStatus.AccessMismatch, lookupResult.Status);
        Assert.Null(lookupResult.Entry);
        Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, prepareResult.Status);
        Assert.Null(prepareResult.Entry);
        Assert.Equal(0, scopeFactory.CreateCount);
    }

    [Theory]
    [InlineData("null_uow")]
    [InlineData("null_db")]
    [InlineData("null_clock")]
    [InlineData("null_fence")]
    [InlineData("null_resolver")]
    public void Repository_CreateTelegramFenced_rejects_null_dependencies(string caseName)
    {
        var (_, _, _, _, fence, _, _) = CreateValidFixture();
        using var db = CreateUnusedDbContext();
        var uow = new ThrowingUnitOfWork();
        var resolver = new StubIdentityResolver();

        Assert.Throws<ArgumentNullException>(() =>
            InventoryReceiptRepository.CreateTelegramFenced(
                caseName == "null_uow" ? null! : uow,
                caseName == "null_db" ? null! : db,
                caseName == "null_clock" ? null! : TimeProvider.System,
                caseName == "null_fence" ? null! : fence,
                caseName == "null_resolver" ? null! : resolver
            )
        );
    }

    [Theory]
    [InlineData("blank_bot_key")]
    [InlineData("non_utc_deadline")]
    [InlineData("zero_update")]
    [InlineData("slash_text")]
    public void Repository_CreateTelegramFenced_rejects_unusable_fence(string caseName)
    {
        var (_, _, _, _, fence, _, _) = CreateValidFixture();
        var badFence = MutateFence(fence, caseName)!;
        using var db = CreateUnusedDbContext();

        Assert.Throws<ArgumentException>(() =>
            InventoryReceiptRepository.CreateTelegramFenced(
                new ThrowingUnitOfWork(),
                db,
                TimeProvider.System,
                badFence,
                new StubIdentityResolver()
            )
        );
    }

    [Theory]
    [InlineData("foreign_owner")]
    [InlineData("wrong_key")]
    [InlineData("hyphenated_key")]
    public async Task Repository_CreateTelegramFenced_throws_non_sensitive_authority_exception_before_transaction(
        string caseName
    )
    {
        var (ownerId, inboxId, _, _, fence, _, _) = CreateValidFixture();
        using var db = CreateUnusedDbContext();
        var uow = new ThrowingUnitOfWork();
        var repo = InventoryReceiptRepository.CreateTelegramFenced(
            uow,
            db,
            TimeProvider.System,
            fence,
            new StubIdentityResolver()
        );
        var requestedOwner = caseName == "foreign_owner" ? Guid.NewGuid() : ownerId;
        var requestedKey = caseName switch
        {
            "wrong_key" => "custom-key-secret-value",
            "hyphenated_key" => $"telegram-receipt:{inboxId:D}",
            _ => $"telegram-receipt:{inboxId:N}",
        };
        var receipt = new PreparedInventoryReceipt(
            requestedKey,
            validHash,
            "Pilsner",
            1000m,
            "g",
            Guid.NewGuid(),
            "Malt",
            new DateOnly(2026, 12, 31)
        );

        var ex = await Assert.ThrowsAsync<TelegramReceiptMutationAuthorityException>(() =>
            repo.RecordReceiptAsync(requestedOwner, receipt)
        );

        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.DoesNotContain(defaultText, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(defaultBotKey, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(requestedKey, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            ownerId.ToString("N"),
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task Repository_CreateTelegramFenced_preserves_caller_cancellation_before_transaction()
    {
        var (ownerId, inboxId, _, _, fence, _, _) = CreateValidFixture();
        using var db = CreateUnusedDbContext();
        var uow = new ThrowingUnitOfWork();
        var repo = InventoryReceiptRepository.CreateTelegramFenced(
            uow,
            db,
            TimeProvider.System,
            fence,
            new StubIdentityResolver()
        );
        var receipt = new PreparedInventoryReceipt(
            $"telegram-receipt:{inboxId:N}",
            validHash,
            "Pilsner",
            1000m,
            "g",
            Guid.NewGuid(),
            "Malt",
            new DateOnly(2026, 12, 31)
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repo.RecordReceiptAsync(ownerId, receipt, cts.Token)
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
    }

    private static BrewBotDbContext CreateUnusedDbContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused_offline_test;Username=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    private static (
        Guid OwnerId,
        Guid InboxId,
        TelegramInboxBindReceipt Receipt,
        TelegramInboxBoundMessage Bound,
        TelegramReceiptPreparationFence Fence,
        InventoryReceiptIdentity Identity,
        InventoryReceiptRecoveryLookup Lookup
    ) CreateValidFixture(string? verifiedBotKey = null)
    {
        var ownerId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var inboxId = Guid.NewGuid();
        var receipt = new TelegramInboxBindReceipt(
            new TelegramInboxLeaseFence(inboxId, Guid.NewGuid(), 4L, baseUtc.AddMinutes(2)),
            ownerId,
            identityId
        );
        var bound = new TelegramInboxBoundMessage(
            new TelegramSlashMessage(
                inboxId,
                defaultSenderId,
                defaultSenderId,
                ownerId,
                defaultText
            )
            {
                VerifiedBotKey = verifiedBotKey,
            },
            defaultMessageId
        )
        {
            UpdateId = defaultUpdateId,
        };
        var fence = new TelegramReceiptPreparationFence(defaultBotKey, receipt, bound);
        var route = new InventoryReceiptRoute(
            defaultBotKey,
            defaultSenderId.ToString(CultureInfo.InvariantCulture)
        );
        var identity = new InventoryReceiptIdentity(
            route,
            defaultUpdateId,
            defaultMessageId,
            inboxId
        );
        var lookup = new InventoryReceiptRecoveryLookup(route, defaultUpdateId, defaultMessageId);
        return (ownerId, inboxId, receipt, bound, fence, identity, lookup);
    }

    private static TelegramReceiptPreparationFence? MutateFence(
        TelegramReceiptPreparationFence fence,
        string caseName
    ) =>
        caseName switch
        {
            "null_fence" => null,
            "blank_bot_key" => fence with { BotKey = "   " },
            "padded_bot_key" => fence with { BotKey = " " + defaultBotKey },
            "nul_bot_key" => fence with { BotKey = "primary\0bot" },
            "non_utc_deadline" => fence with
            {
                BindReceipt = fence.BindReceipt with
                {
                    Fence = fence.BindReceipt.Fence with
                    {
                        LeaseUntil = new DateTimeOffset(
                            2026,
                            12,
                            31,
                            14,
                            2,
                            0,
                            TimeSpan.FromHours(3)
                        ),
                    },
                },
            },
            "zero_update" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with { UpdateId = 0L },
            },
            "negative_update" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with { UpdateId = -1L },
            },
            "zero_message" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with { TelegramMessageId = 0L },
            },
            "group_chat" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with { PrivateChatId = -100123L },
                },
            },
            "owner_mismatch" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with
                    {
                        VerifiedOwnerUserId = Guid.NewGuid(),
                    },
                },
            },
            "correlation_mismatch" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with
                    {
                        CorrelationId = Guid.NewGuid(),
                    },
                },
            },
            "wrong_verified_bot_key" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with
                    {
                        VerifiedBotKey = "other-bot",
                    },
                },
            },
            "slash_text" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with { Text = "/status" },
                },
            },
            "nul_text" => fence with
            {
                OriginalBoundMessage = fence.OriginalBoundMessage with
                {
                    Message = fence.OriginalBoundMessage.Message with { Text = "malt\0kg" },
                },
            },
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };

    private sealed class FixedActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public int CreateCount { get; private set; }

        public IServiceScope CreateScope()
        {
            this.CreateCount++;
            throw new InvalidOperationException("Scope must not be created.");
        }
    }

    private sealed class StubIdentityResolver : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Resolver must not be called.");
    }

    private sealed class ThrowingUnitOfWork : IUnitOfWork
    {
        public int BeginTransactionCalls { get; private set; }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class => throw new NotSupportedException();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginTransactionCalls++;
            throw new InvalidOperationException("Transaction must not be started.");
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
