using System.Globalization;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramReceiptPreparationFenceTests
{
    private const string defaultBotKey = "primary-bot";
    private const long defaultSenderId = 9_100_000_001L;
    private const long defaultUpdateId = 42_001L;
    private const long defaultMessageId = 7_001L;
    private const string defaultText = "получил 2 кг солода пилснер";
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);

    private static (
        Guid OwnerId,
        Guid IdentityId,
        Guid InboxId,
        TelegramInboxBindReceipt Receipt,
        TelegramInboxBoundMessage Bound,
        TelegramReceiptPreparationFence Fence,
        InventoryReceiptIdentity Identity
    ) CreateValidFixture(string? verifiedBotKey = null)
    {
        var ownerId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var inboxId = Guid.NewGuid();
        var receipt = new TelegramInboxBindReceipt(
            new TelegramInboxLeaseFence(inboxId, Guid.NewGuid(), 3L, baseUtc.AddMinutes(2)),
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
        var identity = new InventoryReceiptIdentity(
            new InventoryReceiptRoute(
                defaultBotKey,
                defaultSenderId.ToString(CultureInfo.InvariantCulture)
            ),
            defaultUpdateId,
            defaultMessageId,
            inboxId
        );
        return (ownerId, identityId, inboxId, receipt, bound, fence, identity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(defaultBotKey)]
    public void Valid_private_ordinary_projection_and_matching_identity_succeed(
        string? verifiedBotKey
    )
    {
        var (ownerId, _, _, _, bound, fence, identity) = CreateValidFixture(verifiedBotKey);

        Assert.True(fence.IsUsable());
        Assert.True(fence.MatchesRequestedIdentity(ownerId, ownerId, identity));
        Assert.True(fence.MatchesRechecked(bound, ownerId, ownerId, identity));
    }

    [Theory]
    [InlineData("null_bot_key")]
    [InlineData("blank_bot_key")]
    [InlineData("leading_space_bot_key")]
    [InlineData("trailing_space_bot_key")]
    [InlineData("nul_bot_key")]
    [InlineData("null_receipt")]
    [InlineData("null_fence")]
    [InlineData("empty_inbox_id")]
    [InlineData("empty_lease_token")]
    [InlineData("zero_version")]
    [InlineData("non_utc_deadline")]
    [InlineData("empty_owner_id")]
    [InlineData("empty_identity_id")]
    [InlineData("null_bound")]
    [InlineData("null_message")]
    [InlineData("zero_update_id")]
    [InlineData("negative_update_id")]
    [InlineData("zero_message_id")]
    [InlineData("negative_message_id")]
    [InlineData("non_positive_sender")]
    [InlineData("group_chat_mismatch")]
    [InlineData("correlation_mismatch")]
    [InlineData("owner_mismatch")]
    [InlineData("wrong_verified_bot_key")]
    [InlineData("blank_text")]
    [InlineData("nul_text")]
    [InlineData("slash_text")]
    [InlineData("leading_space_slash_text")]
    public void Unusable_fence_fails_closed(string caseName)
    {
        var (ownerId, identityId, inboxId, receipt, bound, fence, identity) = CreateValidFixture();
        var badFence = caseName switch
        {
            "null_bot_key" => fence with { BotKey = null! },
            "blank_bot_key" => fence with { BotKey = "   " },
            "leading_space_bot_key" => fence with { BotKey = " " + defaultBotKey },
            "trailing_space_bot_key" => fence with { BotKey = defaultBotKey + " " },
            "nul_bot_key" => fence with { BotKey = "primary\0bot" },
            "null_receipt" => fence with { BindReceipt = null! },
            "null_fence" => fence with { BindReceipt = receipt with { Fence = null! } },
            "empty_inbox_id" => fence with
            {
                BindReceipt = receipt with { Fence = receipt.Fence with { InboxId = Guid.Empty } },
            },
            "empty_lease_token" => fence with
            {
                BindReceipt = receipt with
                {
                    Fence = receipt.Fence with { LeaseToken = Guid.Empty },
                },
            },
            "zero_version" => fence with
            {
                BindReceipt = receipt with
                {
                    Fence = receipt.Fence with { ConcurrencyVersion = 0L },
                },
            },
            "non_utc_deadline" => fence with
            {
                BindReceipt = receipt with
                {
                    Fence = receipt.Fence with
                    {
                        LeaseUntil = new DateTimeOffset(
                            2026,
                            12,
                            31,
                            13,
                            2,
                            0,
                            TimeSpan.FromHours(3)
                        ),
                    },
                },
            },
            "empty_owner_id" => fence with
            {
                BindReceipt = receipt with { VerifiedOwnerUserId = Guid.Empty },
            },
            "empty_identity_id" => fence with
            {
                BindReceipt = receipt with { IdentityId = Guid.Empty },
            },
            "null_bound" => fence with { OriginalBoundMessage = null! },
            "null_message" => fence with { OriginalBoundMessage = bound with { Message = null! } },
            "zero_update_id" => fence with { OriginalBoundMessage = bound with { UpdateId = 0L } },
            "negative_update_id" => fence with
            {
                OriginalBoundMessage = bound with { UpdateId = -5L },
            },
            "zero_message_id" => fence with
            {
                OriginalBoundMessage = bound with { TelegramMessageId = 0L },
            },
            "negative_message_id" => fence with
            {
                OriginalBoundMessage = bound with { TelegramMessageId = -9L },
            },
            "non_positive_sender" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { SenderTelegramUserId = 0L, PrivateChatId = 0L },
                },
            },
            "group_chat_mismatch" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { PrivateChatId = -100123456L },
                },
            },
            "correlation_mismatch" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { CorrelationId = Guid.NewGuid() },
                },
            },
            "owner_mismatch" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { VerifiedOwnerUserId = Guid.NewGuid() },
                },
            },
            "wrong_verified_bot_key" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { VerifiedBotKey = "other-bot" },
                },
            },
            "blank_text" => fence with
            {
                OriginalBoundMessage = bound with { Message = bound.Message with { Text = "   " } },
            },
            "nul_text" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { Text = "malt\0kg" },
                },
            },
            "slash_text" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { Text = "/status" },
                },
            },
            "leading_space_slash_text" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { Text = "  /brew 1" },
                },
            },
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };

        Assert.NotEqual(Guid.Empty, identityId);
        Assert.NotEqual(Guid.Empty, inboxId);
        Assert.False(badFence.IsUsable());
        Assert.False(badFence.MatchesRequestedIdentity(ownerId, ownerId, identity));
        Assert.False(badFence.MatchesRechecked(bound, ownerId, ownerId, identity));
    }

    [Theory]
    [InlineData("other_bot_case")]
    [InlineData("other_bot_name")]
    [InlineData("other_chat")]
    [InlineData("non_canonical_chat_plus")]
    [InlineData("non_canonical_chat_leading_zero")]
    [InlineData("non_null_thread")]
    [InlineData("empty_thread")]
    [InlineData("other_correlation")]
    [InlineData("other_update")]
    [InlineData("other_message")]
    public void Requested_identity_mismatch_fails_closed(string caseName)
    {
        var (ownerId, _, _, _, bound, fence, identity) = CreateValidFixture();
        var badIdentity = caseName switch
        {
            "other_bot_case" => identity with
            {
                Route = identity.Route with { BotKey = "Primary-Bot" },
            },
            "other_bot_name" => identity with
            {
                Route = identity.Route with { BotKey = "other-bot" },
            },
            "other_chat" => identity with { Route = identity.Route with { ChatKey = "999999" } },
            "non_canonical_chat_plus" => identity with
            {
                Route = identity.Route with
                {
                    ChatKey = "+" + defaultSenderId.ToString(CultureInfo.InvariantCulture),
                },
            },
            "non_canonical_chat_leading_zero" => identity with
            {
                Route = identity.Route with
                {
                    ChatKey = "0" + defaultSenderId.ToString(CultureInfo.InvariantCulture),
                },
            },
            "non_null_thread" => identity with
            {
                Route = identity.Route with { ThreadKey = "thread-1" },
            },
            "empty_thread" => identity with { Route = identity.Route with { ThreadKey = "" } },
            "other_correlation" => identity with { CorrelationId = Guid.NewGuid() },
            "other_update" => identity with { UpdateId = defaultUpdateId + 1L },
            "other_message" => identity with { TelegramMessageId = defaultMessageId + 1L },
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };

        Assert.False(fence.MatchesRequestedIdentity(ownerId, ownerId, badIdentity));
        Assert.False(fence.MatchesRechecked(bound, ownerId, ownerId, badIdentity));
    }

    [Theory]
    [InlineData("null_rechecked")]
    [InlineData("changed_update")]
    [InlineData("zero_update")]
    [InlineData("changed_message_id")]
    [InlineData("changed_text")]
    [InlineData("changed_sender")]
    [InlineData("changed_chat")]
    [InlineData("changed_owner")]
    [InlineData("changed_correlation")]
    [InlineData("changed_bot_key")]
    [InlineData("slash_text")]
    public void Rechecked_bound_mismatch_fails_closed(string caseName)
    {
        var (ownerId, _, _, _, bound, fence, identity) = CreateValidFixture();
        TelegramInboxBoundMessage? rechecked = caseName switch
        {
            "null_rechecked" => null,
            "changed_update" => bound with { UpdateId = defaultUpdateId + 1L },
            "zero_update" => bound with { UpdateId = 0L },
            "changed_message_id" => bound with { TelegramMessageId = defaultMessageId + 1L },
            "changed_text" => bound with { Message = bound.Message with { Text = "другой текст" } },
            "changed_sender" => bound with
            {
                Message = bound.Message with { SenderTelegramUserId = defaultSenderId + 1L },
            },
            "changed_chat" => bound with
            {
                Message = bound.Message with { PrivateChatId = defaultSenderId + 1L },
            },
            "changed_owner" => bound with
            {
                Message = bound.Message with { VerifiedOwnerUserId = Guid.NewGuid() },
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

        Assert.False(fence.MatchesRechecked(rechecked, ownerId, ownerId, identity));
    }

    [Fact]
    public void Foreign_or_empty_actor_fails_closed()
    {
        var (ownerId, _, _, _, bound, fence, identity) = CreateValidFixture();
        var foreignId = Guid.NewGuid();

        Assert.False(fence.MatchesRequestedIdentity(ownerId, foreignId, identity));
        Assert.False(fence.MatchesRequestedIdentity(foreignId, foreignId, identity));
        Assert.False(fence.MatchesRequestedIdentity(ownerId, Guid.Empty, identity));
        Assert.False(fence.MatchesRechecked(bound, ownerId, foreignId, identity));
        Assert.False(fence.MatchesRechecked(bound, foreignId, foreignId, identity));
        Assert.False(fence.MatchesRechecked(bound, ownerId, Guid.Empty, identity));
    }

    [Theory]
    [InlineData("null_fence")]
    [InlineData("default_fields")]
    [InlineData("zero_update")]
    [InlineData("slash_text")]
    [InlineData("wrong_bot")]
    [InlineData("non_null_thread")]
    [InlineData("foreign_actor")]
    public async Task Fenced_store_returns_AccessMismatch_before_creating_scope_and_never_falls_back(
        string caseName
    )
    {
        var (ownerId, _, _, _, bound, fence, identity) = CreateValidFixture();
        var scopeFactory = new ThrowingScopeFactory();
        var actor = new FixedActorContext(
            caseName == "foreign_actor" ? Guid.NewGuid() : ownerId,
            canMutateDomain: true
        );
        TelegramReceiptPreparationFence badFence = caseName switch
        {
            "null_fence" => null!,
            "default_fields" => new TelegramReceiptPreparationFence(null!, null!, null!),
            "zero_update" => fence with { OriginalBoundMessage = bound with { UpdateId = 0L } },
            "slash_text" => fence with
            {
                OriginalBoundMessage = bound with
                {
                    Message = bound.Message with { Text = "/status" },
                },
            },
            "wrong_bot" => fence with { BotKey = "other-bot" },
            "non_null_thread" => fence,
            "foreign_actor" => fence,
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };
        var requestedIdentity =
            caseName == "non_null_thread"
                ? identity with
                {
                    Route = identity.Route with { ThreadKey = "topic-9" },
                }
                : identity;

        var store = InventoryReceiptRecoveryStore.CreateTelegramFenced(
            actor,
            scopeFactory,
            TimeProvider.System,
            badFence
        );

        var result = await store.PrepareOrGetAsync(
            actor.UserId,
            requestedIdentity,
            new InventoryReceiptArguments("Pilsner Malt", 2.5m, "kg"),
            "fenced-prep-key"
        );

        Assert.Equal(ReceiptJournalPrepareStatus.AccessMismatch, result.Status);
        Assert.Null(result.Entry);
        Assert.Equal(0, scopeFactory.CreateCount);
    }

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
}
