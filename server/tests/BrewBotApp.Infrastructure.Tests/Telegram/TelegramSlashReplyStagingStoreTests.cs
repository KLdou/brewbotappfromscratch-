using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramSlashReplyStagingStoreTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 770001L;
    private const long telegramMessageId = 91001L;
    private const string exactText = "  /status 🍺\nnow  ";
    private const string unusedConnectionString =
        "Host=127.0.0.1;Port=1;Database=unused_staging_test;Username=unused";

    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid userB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid identityA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid inboxA = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid inboxB = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid leaseToken = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid conversationId = Guid.Parse(
        "77777777-7777-7777-7777-777777777777"
    );
    private static readonly Guid messageId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid outboxId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    [Fact]
    public async Task AddTelegramSlashReads_registers_scoped_staging_store_only_for_opt_in_slash_scopes_and_no_sender()
    {
        var defaultServices = new ServiceCollection();
        defaultServices.AddBrewBotApplication();
        defaultServices.AddBrewBotPersistence(unusedConnectionString);

        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(ITelegramSlashReplyStagingStore)
        );
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(ITelegramPlainTextSender)
        );

        var slashServices = new ServiceCollection();
        slashServices.AddBrewBotApplication();
        slashServices.AddBrewBotPersistence(unusedConnectionString);
        slashServices.AddTelegramSlashReads();

        var descriptor = Assert.Single(
            slashServices,
            d => d.ServiceType == typeof(ITelegramSlashReplyStagingStore)
        );
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Equal(typeof(TelegramSlashReplyStagingStore), descriptor.ImplementationType);
        Assert.DoesNotContain(
            slashServices,
            d => d.ServiceType == typeof(ITelegramPlainTextSender)
        );
        var deliveryDescriptor = Assert.Single(
            slashServices,
            d => d.ServiceType == typeof(ITelegramReplyDeliveryStore)
        );
        Assert.Equal(ServiceLifetime.Scoped, deliveryDescriptor.Lifetime);
        Assert.Equal(typeof(TelegramReplyDeliveryStore), deliveryDescriptor.ImplementationType);
        Assert.DoesNotContain(
            slashServices,
            d => d.ServiceType == typeof(TelegramReplyDeliveryWorker)
        );

        await using var provider = slashServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();
        var s1a = scope1.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        var s1b = scope1.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        var s2 = scope2.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        Assert.IsType<TelegramSlashReplyStagingStore>(s1a);
        Assert.Same(s1a, s1b);
        Assert.NotSame(s1a, s2);
    }

    [Fact]
    public async Task AddTelegramSlashReads_uses_TryAddScoped_and_preserves_custom_staging_store()
    {
        var custom = new NoopStagingStore();
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddScoped<ITelegramSlashReplyStagingStore>(_ => custom);
        services.AddTelegramSlashReads();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();
        Assert.Same(
            custom,
            scope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>()
        );
    }

    [Fact]
    public async Task Store_validates_botKey_and_cancellation_and_rejects_invalid_receipts_and_text_before_opening_transaction()
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var store = new TelegramSlashReplyStagingStore(
            unitOfWork,
            db,
            TimeProvider.System,
            new UnusedResolver()
        );

        foreach (var badBotKey in new[] { "", " ", " bot", "bot ", "bot\0key" })
        {
            var ex1 = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TryStageAsync(
                    badBotKey,
                    CreateBindReceipt(),
                    CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                    "Reply ok"
                )
            );
            var ex2 = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TryCompleteDuplicateAsync(
                    badBotKey,
                    CreateBindReceipt(),
                    CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate)
                )
            );
            if (!string.IsNullOrWhiteSpace(badBotKey))
            {
                Assert.DoesNotContain(badBotKey, ex1.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(badBotKey, ex2.Message, StringComparison.Ordinal);
            }
        }

        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryStageAsync(
                    botKey,
                    CreateBindReceipt(),
                    CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                    "Reply ok",
                    cts.Token
                )
            );
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryCompleteDuplicateAsync(
                    botKey,
                    CreateBindReceipt(),
                    CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate),
                    cts.Token
                )
            );
        }

        Assert.False(
            await store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate),
                "Reply ok"
            )
        );
        Assert.False(
            await store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt((TelegramConversationAppendDisposition)0),
                "Reply ok"
            )
        );
        Assert.False(
            await store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                "bad\0text"
            )
        );
        Assert.False(
            await store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                "lone\uD800high"
            )
        );
        Assert.False(
            await store.TryCompleteDuplicateAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted)
            )
        );
        Assert.False(
            await store.TryCompleteDuplicateAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.SameInbox)
            )
        );
        Assert.Equal(0, unitOfWork.BeginCalls);
    }

    [Fact]
    public async Task Store_refuses_dirty_or_already_tracked_scope_without_opening_transaction_or_leaking_text()
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var store = new TelegramSlashReplyStagingStore(
            unitOfWork,
            db,
            TimeProvider.System,
            new UnusedResolver()
        );
        const string sensitiveReply = "secret-reply-text-sentinel";

        db.Set<BrewBotApp.Infrastructure.Persistence.Models.Communication.TelegramReplyOutboxRow>()
            .Add(
                new BrewBotApp.Infrastructure.Persistence.Models.Communication.TelegramReplyOutboxRow
                {
                    Id = Guid.NewGuid(),
                    UserId = userA,
                    MessageId = messageId,
                    PlainText = sensitiveReply,
                    Status = "Pending",
                    Attempts = 0,
                    CreatedAt = baseTime,
                    UpdatedAt = baseTime,
                    ConcurrencyVersion = 1L,
                }
            );

        var ex1 = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                sensitiveReply
            )
        );
        var ex2 = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryCompleteDuplicateAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate)
            )
        );

        Assert.DoesNotContain(sensitiveReply, ex1.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(userA.ToString(), ex1.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(userA.ToString(), ex2.Message, StringComparison.Ordinal);
        Assert.Equal(0, unitOfWork.BeginCalls);

        db.ChangeTracker.Clear();
        db.Set<BrewBotApp.Infrastructure.Persistence.Models.Communication.TelegramReplyOutboxRow>()
            .Attach(
                new BrewBotApp.Infrastructure.Persistence.Models.Communication.TelegramReplyOutboxRow
                {
                    Id = Guid.NewGuid(),
                    UserId = userA,
                    MessageId = messageId,
                    PlainText = sensitiveReply,
                    Status = "Pending",
                    Attempts = 0,
                    CreatedAt = baseTime,
                    UpdatedAt = baseTime,
                    ConcurrencyVersion = 1L,
                }
            );

        var ex3 = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryStageAsync(
                botKey,
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                sensitiveReply
            )
        );
        Assert.DoesNotContain(sensitiveReply, ex3.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(userA.ToString(), ex3.Message, StringComparison.Ordinal);
        Assert.Equal(0, unitOfWork.BeginCalls);
    }

    [Theory]
    [InlineData((int)TelegramConversationAppendDisposition.Inserted, "Valid reply", true)]
    [InlineData((int)TelegramConversationAppendDisposition.SameInbox, "Valid reply 🍺", true)]
    [InlineData((int)TelegramConversationAppendDisposition.DuplicateUpdate, "Valid reply", false)]
    [InlineData(0, "Valid reply", false)]
    [InlineData(99, "Valid reply", false)]
    [InlineData((int)TelegramConversationAppendDisposition.Inserted, "", false)]
    [InlineData((int)TelegramConversationAppendDisposition.Inserted, "   \t\n ", false)]
    [InlineData((int)TelegramConversationAppendDisposition.Inserted, "nul\0byte", false)]
    public void IsValidStageInput_enforces_disposition_and_plain_text_rules(
        int dispositionValue,
        string plainText,
        bool expected
    )
    {
        var disposition = (TelegramConversationAppendDisposition)dispositionValue;
        var result = TelegramReplySourceValidation.IsValidStageInput(
            CreateBindReceipt(),
            CreateAppendReceipt(disposition),
            plainText
        );

        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsValidStageInput_rejects_lone_surrogates_and_nul_constructed_at_runtime()
    {
        // Construct lone surrogates at runtime so VSTest UTF-8 InlineData serialization cannot replace them with U+FFFD.
        var badTexts = new[]
        {
            "bad\uD800surrogate",
            "bad\uDC00low",
            "trailing\uD83C",
            "nul\0byte",
        };
        foreach (var badText in badTexts)
        {
            Assert.False(
                TelegramReplySourceValidation.IsValidStageInput(
                    CreateBindReceipt(),
                    CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                    badText
                )
            );
        }
    }

    [Fact]
    public void IsValidStageInput_and_IsValidDuplicateInput_check_max_length_and_receipt_fields()
    {
        var maxText = new string('a', TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        var tooLongText = new string('a', TelegramSlashReplyFormatter.MaxMessageUtf16Length + 1);

        Assert.True(
            TelegramReplySourceValidation.IsValidStageInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                maxText
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidStageInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                tooLongText
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidStageInput(
                CreateBindReceipt() with
                {
                    VerifiedOwnerUserId = Guid.Empty,
                },
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted),
                "ok"
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidStageInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted) with
                {
                    MessageId = Guid.Empty,
                },
                "ok"
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidStageInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted) with
                {
                    ConversationId = Guid.Empty,
                },
                "ok"
            )
        );
        Assert.True(
            TelegramReplySourceValidation.IsValidDuplicateInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDuplicateInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.SameInbox)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDuplicateInput(
                CreateBindReceipt(),
                CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDuplicateInput(
                CreateBindReceipt(),
                CreateAppendReceipt((TelegramConversationAppendDisposition)77)
            )
        );
    }

    [Fact]
    public void IsMatchingPrivateConversation_and_source_message_reject_foreign_non_private_altered_and_swapped_rows()
    {
        var verified = CreateVerified(inboxA);
        var appendReceipt = CreateAppendReceipt(TelegramConversationAppendDisposition.Inserted);

        Assert.True(
            TelegramReplySourceValidation.IsMatchingPrivateConversation(
                conversationId,
                new TelegramReplyConversationLockRow
                {
                    ConversationId = conversationId,
                    HasOtherUserHistory = false,
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingPrivateConversation(
                conversationId,
                new TelegramReplyConversationLockRow
                {
                    ConversationId = conversationId,
                    HasOtherUserHistory = true,
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingPrivateConversation(
                conversationId,
                new TelegramReplyConversationLockRow
                {
                    ConversationId = Guid.NewGuid(),
                    HasOtherUserHistory = false,
                }
            )
        );

        var validMessage = CreateSourceMessage(inboxA);
        Assert.True(
            TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                botKey,
                verified,
                appendReceipt,
                validMessage,
                expectSameInbox: true
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                botKey,
                verified,
                appendReceipt,
                validMessage,
                expectSameInbox: false
            )
        );

        var duplicateSource = CreateSourceMessage(inboxB);
        Assert.True(
            TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                botKey,
                verified,
                CreateAppendReceipt(TelegramConversationAppendDisposition.DuplicateUpdate),
                duplicateSource,
                expectSameInbox: false
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                botKey,
                verified,
                appendReceipt,
                duplicateSource,
                expectSameInbox: true
            )
        );

        var invalidMessages = new[]
        {
            CreateSourceMessage(inboxA, userId: userB),
            CreateSourceMessage(inboxA, conversationIdOverride: Guid.NewGuid()),
            CreateSourceMessage(inboxA, messageIdOverride: Guid.NewGuid()),
            CreateSourceMessage(inboxA, role: "Assistant"),
            CreateSourceMessage(inboxA, kind: "VoiceTranscript"),
            CreateSourceMessage(inboxA, botKeyOverride: "other-bot"),
            CreateSourceMessage(inboxA, chatId: senderUserId + 1L),
            CreateSourceMessage(inboxA, telegramMessageIdOverride: telegramMessageId + 1L),
            CreateSourceMessage(inboxA, text: exactText.Trim()),
            CreateSourceMessage(inboxA, text: exactText.ToUpperInvariant()),
            CreateSourceMessage(inboxA, explicitNullInbox: true),
            CreateSourceMessage(Guid.Empty),
        };
        foreach (var badMessage in invalidMessages)
        {
            Assert.False(
                TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                    botKey,
                    verified,
                    appendReceipt,
                    badMessage,
                    expectSameInbox: true
                )
            );
        }
    }

    [Theory]
    [InlineData("Pending", 0, false, false, null)]
    [InlineData("Claimed", 1, true, false, null)]
    [InlineData("Sent", 1, false, true, 555L)]
    [InlineData("Suppressed", 2, false, false, null)]
    public void IsValidOriginalDuplicateOutcome_accepts_valid_durable_outbox_states_including_sent_and_suppressed(
        string status,
        int attempts,
        bool hasLease,
        bool hasSentId,
        long? sentTelegramMessageId
    )
    {
        var verified = CreateVerified(inboxB);
        var snapshot = CreateOriginalOutcome(
            status: status,
            attempts: attempts,
            leaseToken: hasLease ? leaseToken : null,
            leaseUntil: hasLease ? baseTime.AddMinutes(5) : null,
            sentTelegramMessageId: hasSentId ? sentTelegramMessageId : null
        );

        Assert.True(
            TelegramReplySourceValidation.IsValidOriginalDuplicateOutcome(
                botKey,
                verified,
                inboxA,
                messageId,
                snapshot
            )
        );
    }

    [Fact]
    public void IsValidOriginalDuplicateOutcome_rejects_unprocessed_forged_swapped_or_malformed_outcomes()
    {
        var verified = CreateVerified(inboxB);

        // Same inbox (not distinct)
        Assert.False(
            TelegramReplySourceValidation.IsValidOriginalDuplicateOutcome(
                botKey,
                verified,
                inboxB,
                messageId,
                CreateOriginalOutcome(originalInboxId: inboxB)
            )
        );

        var badSnapshots = new[]
        {
            CreateOriginalOutcome(originalStatus: TelegramInboxLeaseTransitions.ClaimedStatus),
            CreateOriginalOutcome(originalStatus: TelegramInboxLeaseTransitions.RejectedStatus),
            CreateOriginalOutcome(originalBotKey: "other-bot"),
            CreateOriginalOutcome(originalTelegramUserId: senderUserId + 1L),
            CreateOriginalOutcome(originalChatId: senderUserId + 1L),
            CreateOriginalOutcome(originalVerifiedUserId: userB),
            CreateOriginalOutcome(originalLeaseOwner: leaseToken),
            CreateOriginalOutcome(originalLeaseUntil: baseTime.AddMinutes(2)),
            CreateOriginalOutcome(originalErrorCode: "access_denied"),
            CreateOriginalOutcome(originalAttempts: 0),
            CreateOriginalOutcome(originalConcurrencyVersion: 0L),
            CreateOriginalOutcome(
                originalRawUpdateJson: $$"""{"message_id":{{telegramMessageId}},"text":"altered"}"""
            ),
            CreateOriginalOutcome(
                originalRawUpdateJson: """{"message_id":91002,"text":"  /status 🍺\nnow  "}"""
            ),
            CreateOriginalOutcome(originalRawUpdateJson: "not-json"),
            CreateOriginalOutcome(originalRawUpdateJson: null),
            CreateOriginalOutcome(outboxIdOverride: Guid.Empty),
            CreateOriginalOutcome(outboxUserId: userB),
            CreateOriginalOutcome(outboxMessageId: Guid.NewGuid()),
            CreateOriginalOutcome(outboxPlainText: "bad\0reply"),
            CreateOriginalOutcome(outboxPlainText: "lone\uD800high"),
            CreateOriginalOutcome(status: "Unknown"),
            CreateOriginalOutcome(status: "Sent", attempts: 1, sentTelegramMessageId: null),
            CreateOriginalOutcome(status: "Pending", attempts: 0, sentTelegramMessageId: 12L),
            CreateOriginalOutcome(
                status: "Pending",
                attempts: 0,
                leaseToken: leaseToken,
                leaseUntil: baseTime.AddMinutes(2)
            ),
            CreateOriginalOutcome(
                status: "Claimed",
                attempts: 1,
                leaseToken: leaseToken,
                leaseUntil: baseTime.AddSeconds(5)
            ),
            CreateOriginalOutcome(status: "Suppressed", attempts: 0),
            CreateOriginalOutcome(outboxUpdatedAt: baseTime.AddSeconds(-1)),
            CreateOriginalOutcome(outboxVersion: 0L),
        };

        foreach (var bad in badSnapshots)
        {
            Assert.False(
                TelegramReplySourceValidation.IsValidOriginalDuplicateOutcome(
                    botKey,
                    verified,
                    inboxA,
                    messageId,
                    bad
                )
            );
        }
    }

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(unusedConnectionString)
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramInboxBindReceipt CreateBindReceipt(Guid? targetInboxId = null) =>
        new(
            new TelegramInboxLeaseFence(
                targetInboxId ?? inboxA,
                leaseToken,
                3L,
                baseTime.AddMinutes(2)
            ),
            userA,
            identityA
        );

    private static TelegramConversationAppendReceipt CreateAppendReceipt(
        TelegramConversationAppendDisposition disposition
    ) => new(messageId, conversationId, disposition);

    private static VerifiedTelegramBoundInbox CreateVerified(Guid currentInboxId) =>
        new(
            new TelegramInboxBoundMessage(
                new TelegramSlashMessage(
                    currentInboxId,
                    senderUserId,
                    senderUserId,
                    userA,
                    exactText
                ),
                telegramMessageId
            ),
            baseTime.AddMinutes(2),
            senderUserId,
            userA,
            identityA
        );

    private static TelegramReplySourceMessageRow CreateSourceMessage(
        Guid sourceInboxId,
        Guid? messageIdOverride = null,
        Guid? conversationIdOverride = null,
        Guid? userId = null,
        bool explicitNullInbox = false,
        string role = "User",
        string kind = "Text",
        string? botKeyOverride = botKey,
        long? chatId = senderUserId,
        long? telegramMessageIdOverride = telegramMessageId,
        string text = exactText
    ) =>
        new()
        {
            MessageId = messageIdOverride ?? messageId,
            ConversationId = conversationIdOverride ?? conversationId,
            UserId = userId ?? userA,
            InboxId = explicitNullInbox ? null : sourceInboxId,
            Role = role,
            Kind = kind,
            BotKey = botKeyOverride,
            ChatId = chatId,
            TelegramMessageId = telegramMessageIdOverride,
            Text = text,
        };

    private static TelegramReplyOriginalOutcomeRow CreateOriginalOutcome(
        Guid? originalInboxId = null,
        string originalBotKey = botKey,
        long? originalTelegramUserId = senderUserId,
        Guid? originalVerifiedUserId = null,
        long? originalChatId = senderUserId,
        string originalStatus = TelegramInboxLeaseTransitions.ProcessedStatus,
        string? originalRawUpdateJson =
            """{"message_id":91001,"text":"  /status \uD83C\uDF7A\nnow  "}""",
        Guid? originalLeaseOwner = null,
        DateTimeOffset? originalLeaseUntil = null,
        int originalAttempts = 1,
        string? originalErrorCode = null,
        long originalConcurrencyVersion = 4L,
        Guid? outboxIdOverride = null,
        Guid? outboxUserId = null,
        Guid? outboxMessageId = null,
        string outboxPlainText = "Brew session selection required.",
        string status = "Pending",
        int attempts = 0,
        Guid? leaseToken = null,
        DateTimeOffset? leaseUntil = null,
        long? sentTelegramMessageId = null,
        DateTimeOffset? outboxCreatedAt = null,
        DateTimeOffset? outboxUpdatedAt = null,
        long outboxVersion = 1L
    ) =>
        new()
        {
            OriginalInboxId = originalInboxId ?? inboxA,
            OriginalBotKey = originalBotKey,
            OriginalTelegramUserId = originalTelegramUserId,
            OriginalVerifiedUserId = originalVerifiedUserId ?? userA,
            OriginalChatId = originalChatId,
            OriginalStatus = originalStatus,
            OriginalRawUpdateJson = originalRawUpdateJson,
            OriginalLeaseOwner = originalLeaseOwner,
            OriginalLeaseUntil = originalLeaseUntil,
            OriginalAttempts = originalAttempts,
            OriginalErrorCode = originalErrorCode,
            OriginalConcurrencyVersion = originalConcurrencyVersion,
            OutboxId = outboxIdOverride ?? outboxId,
            OutboxUserId = outboxUserId ?? userA,
            OutboxMessageId = outboxMessageId ?? messageId,
            OutboxPlainText = outboxPlainText,
            OutboxStatus = status,
            OutboxAttempts = attempts,
            OutboxLeaseToken = leaseToken,
            OutboxLeaseUntil = leaseUntil,
            OutboxSentTelegramMessageId = sentTelegramMessageId,
            OutboxCreatedAt = outboxCreatedAt ?? baseTime,
            OutboxUpdatedAt = outboxUpdatedAt ?? baseTime.AddSeconds(5),
            OutboxConcurrencyVersion = outboxVersion,
        };

    private sealed class NoopStagingStore : ITelegramSlashReplyStagingStore
    {
        public Task<bool> TryStageAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            string plainText,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(false);

        public Task<bool> TryCompleteDuplicateAsync(
            string botKey,
            TelegramInboxBindReceipt bindReceipt,
            TelegramConversationAppendReceipt appendReceipt,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(false);
    }

    private sealed class UnusedResolver : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Resolver must not be invoked.");
    }

    private sealed class FailingUnitOfWork : IUnitOfWork
    {
        public int BeginCalls { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginCalls++;
            throw new InvalidOperationException("Transaction must not be opened.");
        }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => throw new NotSupportedException();

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => throw new NotSupportedException();

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class => throw new NotSupportedException();

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TResult> ExecuteAsync<TResult>(
            Func<IUnitOfWorkScope, CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
