using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramConversationMatchTests
{
    private const string trustedBotKey = "primary-bot";
    private const long senderAndChatId = 700123456L;
    private const long telegramMessageId = 9001L;
    private const string messageText = "/status batch-42";

    private static readonly DateTimeOffset leaseUntilUtc = new(
        2026,
        12,
        30,
        15,
        0,
        0,
        TimeSpan.Zero
    );
    private static readonly Guid inboxId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherInboxId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid leaseToken = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ownerUserId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid otherUserId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid identityId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid otherIdentityId = Guid.Parse(
        "77777777-7777-7777-7777-777777777777"
    );
    private static readonly Guid messageId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid otherMessageId = Guid.Parse(
        "99999999-9999-9999-9999-999999999999"
    );
    private static readonly Guid conversationId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
    );
    private static readonly Guid rotatedConversationId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
    );

    private static TelegramInboxBindReceipt CreateReceipt(
        Guid? overrideInboxId = null,
        Guid? overrideLeaseToken = null,
        long concurrencyVersion = 3L,
        DateTimeOffset? overrideLeaseUntil = null,
        Guid? overrideOwnerUserId = null,
        Guid? overrideIdentityId = null
    ) =>
        new(
            new TelegramInboxLeaseFence(
                overrideInboxId ?? TelegramConversationMatchTests.inboxId,
                overrideLeaseToken ?? TelegramConversationMatchTests.leaseToken,
                concurrencyVersion,
                overrideLeaseUntil ?? TelegramConversationMatchTests.leaseUntilUtc
            ),
            overrideOwnerUserId ?? TelegramConversationMatchTests.ownerUserId,
            overrideIdentityId ?? TelegramConversationMatchTests.identityId
        );

    private static TelegramInboxBoundMessage CreateBoundMessage(
        Guid? correlationId = null,
        long? senderUserId = null,
        long? privateChatId = null,
        Guid? verifiedOwnerUserId = null,
        string? text = TelegramConversationMatchTests.messageText,
        long? messageIdOverride = null,
        string? verifiedBotKey = null
    ) =>
        new(
            new TelegramSlashMessage(
                correlationId ?? TelegramConversationMatchTests.inboxId,
                senderUserId ?? TelegramConversationMatchTests.senderAndChatId,
                privateChatId ?? TelegramConversationMatchTests.senderAndChatId,
                verifiedOwnerUserId ?? TelegramConversationMatchTests.ownerUserId,
                text
            )
            {
                VerifiedBotKey = verifiedBotKey,
            },
            messageIdOverride ?? TelegramConversationMatchTests.telegramMessageId
        );

    private static TelegramConversationMatchCandidate CreateCandidate(
        Guid? overrideMessageId = null,
        Guid? overrideConversationId = null,
        Guid? overrideIdentityId = null,
        Guid? overrideUserId = null,
        Guid? overrideInboxId = null,
        bool useNullInboxId = false,
        string role = "User",
        string kind = "Text",
        string? botKey = TelegramConversationMatchTests.trustedBotKey,
        long? chatId = TelegramConversationMatchTests.senderAndChatId,
        long? overrideTelegramMessageId = TelegramConversationMatchTests.telegramMessageId,
        string text = TelegramConversationMatchTests.messageText
    ) =>
        new(
            overrideMessageId ?? TelegramConversationMatchTests.messageId,
            overrideConversationId ?? TelegramConversationMatchTests.conversationId,
            overrideIdentityId ?? TelegramConversationMatchTests.identityId,
            overrideUserId ?? TelegramConversationMatchTests.ownerUserId,
            useNullInboxId ? null : (overrideInboxId ?? TelegramConversationMatchTests.inboxId),
            role,
            kind,
            botKey,
            chatId,
            overrideTelegramMessageId,
            text
        );

    [Fact]
    public void Outcome_enum_defines_only_exact_expected_members()
    {
        var names = Enum.GetNames<TelegramConversationMatchOutcome>();
        Assert.Equal(["NoMatch", "SameInbox", "DuplicateUpdate", "Conflict"], names);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(TelegramConversationMatchTests.trustedBotKey)]
    public void Classify_returns_NoMatch_only_for_zero_rows_and_valid_input(string? verifiedBotKey)
    {
        var outcome = TelegramConversationMatchClassifier.Classify(
            TelegramConversationMatchTests.trustedBotKey,
            CreateReceipt(),
            CreateBoundMessage(verifiedBotKey: verifiedBotKey),
            []
        );

        Assert.Equal(TelegramConversationMatchOutcome.NoMatch, outcome);
    }

    [Theory]
    [InlineData("same-inbox", "exact", "a1", nameof(TelegramConversationMatchOutcome.SameInbox))]
    [InlineData("same-inbox", "rotated", "a2", nameof(TelegramConversationMatchOutcome.SameInbox))]
    [InlineData(
        "different-inbox",
        "exact",
        "b1",
        nameof(TelegramConversationMatchOutcome.DuplicateUpdate)
    )]
    [InlineData(
        "different-inbox",
        "whitespace",
        "b2",
        nameof(TelegramConversationMatchOutcome.DuplicateUpdate)
    )]
    public void Classify_matches_exact_User_Text_candidate_regardless_of_conversation_rotation(
        string inboxCase,
        string bodyCase,
        string verifiedBotCase,
        string expectedOutcome
    )
    {
        var expected = Enum.Parse<TelegramConversationMatchOutcome>(expectedOutcome);
        var candidateInboxId = inboxCase == "same-inbox" ? inboxId : otherInboxId;
        var candidateConversationId =
            bodyCase == "rotated" ? rotatedConversationId : conversationId;
        var exactBody = bodyCase == "whitespace" ? "  /brew  \n\t 🍺 " : messageText;
        var verifiedBotKey = verifiedBotCase.StartsWith('a') ? null : trustedBotKey;

        var outcome = TelegramConversationMatchClassifier.Classify(
            trustedBotKey,
            CreateReceipt(),
            CreateBoundMessage(text: exactBody, verifiedBotKey: verifiedBotKey),
            [
                CreateCandidate(
                    overrideConversationId: candidateConversationId,
                    overrideInboxId: candidateInboxId,
                    text: exactBody
                ),
            ]
        );

        Assert.Equal(expected, outcome);
    }

    [Fact]
    public void Classify_returns_Conflict_on_split_collision_and_multiple_candidates()
    {
        var inboxMatch = CreateCandidate(
            overrideMessageId: messageId,
            overrideInboxId: inboxId,
            overrideTelegramMessageId: telegramMessageId + 1L
        );
        var tupleMatch = CreateCandidate(
            overrideMessageId: otherMessageId,
            overrideInboxId: otherInboxId,
            overrideTelegramMessageId: telegramMessageId
        );

        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(),
                [inboxMatch, tupleMatch]
            )
        );

        var exact = CreateCandidate();
        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(),
                [exact, exact]
            )
        );
    }

    [Fact]
    public void Classify_returns_Conflict_for_null_candidate_list_or_null_element()
    {
        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(),
                null
            )
        );

        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(),
                [null]
            )
        );
    }

    public static TheoryData<string> InvalidInputs() =>
        [
            "bot-null",
            "bot-empty",
            "bot-whitespace",
            "bot-leading-space",
            "bot-trailing-space",
            "bot-nul",
            "receipt-null",
            "receipt-fence-null",
            "receipt-empty-inbox",
            "receipt-empty-lease-token",
            "receipt-version-zero",
            "receipt-version-negative",
            "receipt-non-utc-lease",
            "receipt-empty-owner",
            "receipt-empty-identity",
            "bound-null",
            "bound-message-null",
            "bound-msg-id-zero",
            "bound-msg-id-negative",
            "bound-correlation-mismatch",
            "bound-owner-mismatch",
            "bound-sender-zero",
            "bound-sender-negative",
            "bound-chat-zero",
            "bound-chat-negative",
            "bound-chat-not-sender",
            "bound-text-null",
            "bound-text-empty",
            "bound-text-whitespace",
            "bound-text-nul",
            "bound-verified-bot-mismatch",
            "bound-verified-bot-case",
            "bound-verified-bot-padded",
            "bound-verified-bot-blank",
        ];

    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public void Classify_returns_Conflict_for_invalid_input_even_with_zero_candidates(string kind)
    {
        var (bot, receipt, bound) = BuildInputs(kind);

        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(bot, receipt, bound, [])
        );

        Assert.Equal(
            TelegramConversationMatchOutcome.Conflict,
            TelegramConversationMatchClassifier.Classify(bot, receipt, bound, [CreateCandidate()])
        );
    }

    public static TheoryData<string, bool> CandidateMismatches() =>
        new()
        {
            { "empty-message-id", true },
            { "empty-conversation-id", true },
            { "empty-identity-id", true },
            { "identity-remap", true },
            { "identity-remap", false },
            { "empty-user-id", true },
            { "owner-mismatch", true },
            { "owner-mismatch", false },
            { "null-inbox-id", true },
            { "empty-inbox-id", true },
            { "role-null", true },
            { "role-empty", true },
            { "role-lower", true },
            { "role-assistant", true },
            { "role-system", true },
            { "role-tool", true },
            { "role-padded", true },
            { "kind-null", true },
            { "kind-empty", true },
            { "kind-lower", true },
            { "kind-voice", true },
            { "kind-tool-result", true },
            { "kind-padded", true },
            { "tuple-all-null", true },
            { "tuple-missing-bot", true },
            { "tuple-missing-chat", true },
            { "tuple-missing-msg-id", true },
            { "tuple-only-bot", true },
            { "tuple-only-chat", true },
            { "tuple-only-msg-id", true },
            { "bot-different", true },
            { "bot-case", true },
            { "bot-leading-space", true },
            { "bot-trailing-space", true },
            { "chat-different", true },
            { "different-message-id-same-body", true },
            { "different-message-id-same-body", false },
            { "text-null", true },
            { "text-different-body", true },
            { "text-different-body", false },
            { "text-case", true },
            { "text-leading-whitespace", true },
            { "text-trailing-whitespace", true },
            { "text-newline-diff", true },
            { "text-nul", true },
        };

    [Theory]
    [MemberData(nameof(CandidateMismatches))]
    public void Classify_returns_Conflict_for_candidate_mismatch_or_malformed_row(
        string kind,
        bool sameInbox
    )
    {
        var candidate = BuildCandidate(kind, sameInbox);

        var outcome = TelegramConversationMatchClassifier.Classify(
            trustedBotKey,
            CreateReceipt(),
            CreateBoundMessage(),
            [candidate]
        );

        Assert.Equal(TelegramConversationMatchOutcome.Conflict, outcome);
    }

    [Fact]
    public void Candidate_ToString_redacts_sensitive_text_and_bot_key()
    {
        const string secretText = "secret-brew-note-xyz-987";
        const string secretBot = "secret-bot-token-alias-654";
        var candidate = CreateCandidate(botKey: secretBot, text: secretText);

        var formatted = candidate.ToString();

        Assert.Contains(
            nameof(TelegramConversationMatchCandidate),
            formatted,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(secretText, formatted, StringComparison.Ordinal);
        Assert.DoesNotContain(secretBot, formatted, StringComparison.Ordinal);
        Assert.Contains(messageId.ToString(), formatted, StringComparison.Ordinal);
        Assert.Contains(conversationId.ToString(), formatted, StringComparison.Ordinal);
    }

    private static (
        string? BotKey,
        TelegramInboxBindReceipt? Receipt,
        TelegramInboxBoundMessage? BoundMessage
    ) BuildInputs(string kind) =>
        kind switch
        {
            "bot-null" => (null, CreateReceipt(), CreateBoundMessage()),
            "bot-empty" => ("", CreateReceipt(), CreateBoundMessage()),
            "bot-whitespace" => ("   \t", CreateReceipt(), CreateBoundMessage()),
            "bot-leading-space" => (" primary-bot", CreateReceipt(), CreateBoundMessage()),
            "bot-trailing-space" => ("primary-bot ", CreateReceipt(), CreateBoundMessage()),
            "bot-nul" => ("primary\0bot", CreateReceipt(), CreateBoundMessage()),
            "receipt-null" => (trustedBotKey, null, CreateBoundMessage()),
            "receipt-fence-null" => (
                trustedBotKey,
                new TelegramInboxBindReceipt(null!, ownerUserId, identityId),
                CreateBoundMessage()
            ),
            "receipt-empty-inbox" => (
                trustedBotKey,
                CreateReceipt(overrideInboxId: Guid.Empty),
                CreateBoundMessage(correlationId: Guid.Empty)
            ),
            "receipt-empty-lease-token" => (
                trustedBotKey,
                CreateReceipt(overrideLeaseToken: Guid.Empty),
                CreateBoundMessage()
            ),
            "receipt-version-zero" => (
                trustedBotKey,
                CreateReceipt(concurrencyVersion: 0L),
                CreateBoundMessage()
            ),
            "receipt-version-negative" => (
                trustedBotKey,
                CreateReceipt(concurrencyVersion: -1L),
                CreateBoundMessage()
            ),
            "receipt-non-utc-lease" => (
                trustedBotKey,
                CreateReceipt(
                    overrideLeaseUntil: new DateTimeOffset(
                        2026,
                        12,
                        30,
                        16,
                        0,
                        0,
                        TimeSpan.FromHours(1)
                    )
                ),
                CreateBoundMessage()
            ),
            "receipt-empty-owner" => (
                trustedBotKey,
                CreateReceipt(overrideOwnerUserId: Guid.Empty),
                CreateBoundMessage(verifiedOwnerUserId: Guid.Empty)
            ),
            "receipt-empty-identity" => (
                trustedBotKey,
                CreateReceipt(overrideIdentityId: Guid.Empty),
                CreateBoundMessage()
            ),
            "bound-null" => (trustedBotKey, CreateReceipt(), null),
            "bound-message-null" => (
                trustedBotKey,
                CreateReceipt(),
                new TelegramInboxBoundMessage(null!, telegramMessageId)
            ),
            "bound-msg-id-zero" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(messageIdOverride: 0L)
            ),
            "bound-msg-id-negative" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(messageIdOverride: -5L)
            ),
            "bound-correlation-mismatch" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(correlationId: otherInboxId)
            ),
            "bound-owner-mismatch" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(verifiedOwnerUserId: otherUserId)
            ),
            "bound-sender-zero" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(senderUserId: 0L, privateChatId: 0L)
            ),
            "bound-sender-negative" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(senderUserId: -1L, privateChatId: -1L)
            ),
            "bound-chat-zero" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(privateChatId: 0L)
            ),
            "bound-chat-negative" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(privateChatId: -100L)
            ),
            "bound-chat-not-sender" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(privateChatId: senderAndChatId + 1L)
            ),
            "bound-text-null" => (trustedBotKey, CreateReceipt(), CreateBoundMessage(text: null)),
            "bound-text-empty" => (trustedBotKey, CreateReceipt(), CreateBoundMessage(text: "")),
            "bound-text-whitespace" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(text: " \t\r\n ")
            ),
            "bound-text-nul" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(text: "ok\0bad")
            ),
            "bound-verified-bot-mismatch" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(verifiedBotKey: "other-bot")
            ),
            "bound-verified-bot-case" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(verifiedBotKey: "Primary-Bot")
            ),
            "bound-verified-bot-padded" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(verifiedBotKey: " primary-bot ")
            ),
            "bound-verified-bot-blank" => (
                trustedBotKey,
                CreateReceipt(),
                CreateBoundMessage(verifiedBotKey: "   ")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static TelegramConversationMatchCandidate BuildCandidate(string kind, bool sameInbox)
    {
        var targetInbox = sameInbox ? inboxId : otherInboxId;
        return kind switch
        {
            "empty-message-id" => CreateCandidate(
                overrideMessageId: Guid.Empty,
                overrideInboxId: targetInbox
            ),
            "empty-conversation-id" => CreateCandidate(
                overrideConversationId: Guid.Empty,
                overrideInboxId: targetInbox
            ),
            "empty-identity-id" => CreateCandidate(
                overrideIdentityId: Guid.Empty,
                overrideInboxId: targetInbox
            ),
            "identity-remap" => CreateCandidate(
                overrideIdentityId: otherIdentityId,
                overrideInboxId: targetInbox
            ),
            "empty-user-id" => CreateCandidate(
                overrideUserId: Guid.Empty,
                overrideInboxId: targetInbox
            ),
            "owner-mismatch" => CreateCandidate(
                overrideUserId: otherUserId,
                overrideInboxId: targetInbox
            ),
            "null-inbox-id" => CreateCandidate(useNullInboxId: true),
            "empty-inbox-id" => CreateCandidate(overrideInboxId: Guid.Empty),
            "role-null" => CreateCandidate(overrideInboxId: targetInbox, role: null!),
            "role-empty" => CreateCandidate(overrideInboxId: targetInbox, role: ""),
            "role-lower" => CreateCandidate(overrideInboxId: targetInbox, role: "user"),
            "role-assistant" => CreateCandidate(overrideInboxId: targetInbox, role: "Assistant"),
            "role-system" => CreateCandidate(overrideInboxId: targetInbox, role: "System"),
            "role-tool" => CreateCandidate(overrideInboxId: targetInbox, role: "Tool"),
            "role-padded" => CreateCandidate(overrideInboxId: targetInbox, role: "User "),
            "kind-null" => CreateCandidate(overrideInboxId: targetInbox, kind: null!),
            "kind-empty" => CreateCandidate(overrideInboxId: targetInbox, kind: ""),
            "kind-lower" => CreateCandidate(overrideInboxId: targetInbox, kind: "text"),
            "kind-voice" => CreateCandidate(overrideInboxId: targetInbox, kind: "VoiceTranscript"),
            "kind-tool-result" => CreateCandidate(overrideInboxId: targetInbox, kind: "ToolResult"),
            "kind-padded" => CreateCandidate(overrideInboxId: targetInbox, kind: "Text "),
            "tuple-all-null" => CreateCandidate(
                overrideInboxId: targetInbox,
                botKey: null,
                chatId: null,
                overrideTelegramMessageId: null
            ),
            "tuple-missing-bot" => CreateCandidate(overrideInboxId: targetInbox, botKey: null),
            "tuple-missing-chat" => CreateCandidate(overrideInboxId: targetInbox, chatId: null),
            "tuple-missing-msg-id" => CreateCandidate(
                overrideInboxId: targetInbox,
                overrideTelegramMessageId: null
            ),
            "tuple-only-bot" => CreateCandidate(
                overrideInboxId: targetInbox,
                chatId: null,
                overrideTelegramMessageId: null
            ),
            "tuple-only-chat" => CreateCandidate(
                overrideInboxId: targetInbox,
                botKey: null,
                overrideTelegramMessageId: null
            ),
            "tuple-only-msg-id" => CreateCandidate(
                overrideInboxId: targetInbox,
                botKey: null,
                chatId: null
            ),
            "bot-different" => CreateCandidate(overrideInboxId: targetInbox, botKey: "other-bot"),
            "bot-case" => CreateCandidate(overrideInboxId: targetInbox, botKey: "Primary-Bot"),
            "bot-leading-space" => CreateCandidate(
                overrideInboxId: targetInbox,
                botKey: " primary-bot"
            ),
            "bot-trailing-space" => CreateCandidate(
                overrideInboxId: targetInbox,
                botKey: "primary-bot "
            ),
            "chat-different" => CreateCandidate(
                overrideInboxId: targetInbox,
                chatId: senderAndChatId + 1L
            ),
            "different-message-id-same-body" => CreateCandidate(
                overrideInboxId: targetInbox,
                overrideTelegramMessageId: telegramMessageId + 1L
            ),
            "text-null" => CreateCandidate(overrideInboxId: targetInbox, text: null!),
            "text-different-body" => CreateCandidate(overrideInboxId: targetInbox, text: "/other"),
            "text-case" => CreateCandidate(
                overrideInboxId: targetInbox,
                text: messageText.ToUpperInvariant()
            ),
            "text-leading-whitespace" => CreateCandidate(
                overrideInboxId: targetInbox,
                text: " " + messageText
            ),
            "text-trailing-whitespace" => CreateCandidate(
                overrideInboxId: targetInbox,
                text: messageText + " "
            ),
            "text-newline-diff" => CreateCandidate(
                overrideInboxId: targetInbox,
                text: messageText + "\n"
            ),
            "text-nul" => CreateCandidate(overrideInboxId: targetInbox, text: messageText + "\0"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }
}
