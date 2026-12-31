using System.Globalization;
using System.Reflection;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramReceiptOutboxTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 770001L;
    private const long updateId = 44001L;
    private const long telegramMessageId = 91001L;
    private const long sendResponseMessageId = 999999L;
    private const string validReceiptJson =
        "{\"operationId\":\"aaaaaaaa-1111-2222-3333-444444444444\",\"inventoryItemId\":\"bbbbbbbb-1111-2222-3333-444444444444\",\"inventoryTransactionId\":\"cccccccc-1111-2222-3333-444444444444\",\"receivedAmount\":\"2.500\",\"unit\":\"kg\",\"committedAt\":\"2026-12-31T10:00:00.0000000+00:00\",\"wasReplayed\":false}";
    private const string validCommandErrorJson = "{\"kind\":\"Conflict\",\"field\":\"amount\"}";

    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid inboxId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherInboxId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid identityId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid journalId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public void Concrete_staging_store_exposes_internal_TryStageReceiptAsync_without_breaking_port()
    {
        var method = typeof(TelegramSlashReplyStagingStore).GetMethod(
            "TryStageReceiptAsync",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
        );
        Assert.NotNull(method);
        Assert.True(method.IsAssembly);
        Assert.Equal(typeof(Task<bool>), method.ReturnType);

        var parameters = method.GetParameters();
        Assert.Equal(
            [
                typeof(string),
                typeof(TelegramInboxBindReceipt),
                typeof(TelegramConversationAppendReceipt),
                typeof(string),
                typeof(Guid),
                typeof(CancellationToken),
            ],
            parameters.Select(parameter => parameter.ParameterType)
        );
        Assert.Equal("receiptEntryId", parameters[4].Name);
        Assert.True(parameters[5].HasDefaultValue);

        Assert.Null(typeof(ITelegramSlashReplyStagingStore).GetMethod("TryStageReceiptAsync"));
    }

    [Fact]
    public void Stage_validation_requires_exact_source_and_succeeded_pending_receipt_payload()
    {
        var verified = CreateVerified();
        var valid = CreateSucceededPendingJournal();

        Assert.True(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                valid
            )
        );

        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                Guid.Empty,
                valid
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                Guid.NewGuid(),
                valid
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, userId: otherOwnerId)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, correlationId: otherInboxId)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, botKey: "other-bot")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, chatKey: "999999")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, threadKey: "thread-1")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, primaryUpdateId: updateId + 1)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, telegramMessageId: telegramMessageId + 1)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, deliveryState: "Delivering")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(
                    valid,
                    executionState: "Failed",
                    deliveryState: "NotReady",
                    receiptResultJson: null,
                    commandErrorJson: validCommandErrorJson
                )
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, leaseUntil: baseTime.AddMinutes(1))
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, receiptResultJson: "{}")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, commandErrorJson: validCommandErrorJson)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                Copy(valid, deliveryFailureCode: "delivery_failed")
            )
        );
    }

    [Fact]
    public void Stage_validation_rejects_max_concurrency_version_before_send()
    {
        var verified = CreateVerified();
        var maxVersion = Copy(CreateSucceededPendingJournal(), concurrencyVersion: long.MaxValue);

        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                botKey,
                verified,
                journalId,
                maxVersion
            )
        );
    }

    [Fact]
    public void Failed_receipt_exception_allows_only_exact_primary_source_in_terminal_failed_not_ready()
    {
        var verified = CreateVerified();
        var validFailed = new TelegramReceiptJournalLinkRow
        {
            Id = journalId,
            UserId = ownerId,
            BotKey = botKey,
            ChatKey = senderUserId.ToString(CultureInfo.InvariantCulture),
            ThreadKey = null,
            PrimaryUpdateId = updateId,
            TelegramMessageId = telegramMessageId,
            CorrelationId = inboxId,
            ExecutionState = "Failed",
            DeliveryState = "NotReady",
            LeaseUntil = null,
            ReceiptResultJson = null,
            CommandErrorJson = validCommandErrorJson,
            DeliveryFailureCode = null,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 2L,
        };

        Assert.True(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                validFailed
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, primaryUpdateId: updateId - 1)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, threadKey: "thread-1")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, userId: otherOwnerId)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, correlationId: otherInboxId)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, executionState: "Prepared")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, commandErrorJson: "{\"kind\":\"Unknown\"}")
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                botKey,
                verified,
                Copy(validFailed, receiptResultJson: validReceiptJson)
            )
        );
    }

    [Fact]
    public void Ack_validation_checks_original_source_message_id_and_rejects_max_version_or_bad_timestamps()
    {
        var valid = CreateSucceededPendingJournal();

        Assert.True(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                botKey,
                ownerId,
                inboxId,
                senderUserId,
                updateId,
                telegramMessageId,
                journalId,
                valid
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                botKey,
                ownerId,
                inboxId,
                senderUserId,
                updateId,
                sendResponseMessageId,
                journalId,
                valid
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                botKey,
                ownerId,
                inboxId,
                senderUserId,
                updateId,
                telegramMessageId,
                journalId,
                Copy(valid, concurrencyVersion: long.MaxValue)
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                botKey,
                ownerId,
                inboxId,
                senderUserId,
                updateId,
                telegramMessageId,
                journalId,
                Copy(valid, updatedAt: baseTime.AddSeconds(-1))
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                botKey,
                ownerId,
                inboxId,
                senderUserId,
                updateId,
                telegramMessageId,
                journalId,
                Copy(valid, deliveryState: "Delivered")
            )
        );
    }

    private static VerifiedTelegramBoundInbox CreateVerified() =>
        new(
            new TelegramInboxBoundMessage(
                new TelegramSlashMessage(
                    inboxId,
                    senderUserId,
                    senderUserId,
                    ownerId,
                    "received 2.5 kg malt"
                ),
                telegramMessageId
            )
            {
                UpdateId = updateId,
            },
            baseTime.AddMinutes(2),
            senderUserId,
            ownerId,
            identityId
        );

    private static TelegramReceiptJournalLinkRow CreateSucceededPendingJournal() =>
        new()
        {
            Id = journalId,
            UserId = ownerId,
            BotKey = botKey,
            ChatKey = senderUserId.ToString(CultureInfo.InvariantCulture),
            ThreadKey = null,
            PrimaryUpdateId = updateId,
            TelegramMessageId = telegramMessageId,
            CorrelationId = inboxId,
            ExecutionState = "Succeeded",
            DeliveryState = "Pending",
            LeaseUntil = null,
            ReceiptResultJson = validReceiptJson,
            CommandErrorJson = null,
            DeliveryFailureCode = null,
            CreatedAt = baseTime,
            UpdatedAt = baseTime.AddSeconds(5),
            ConcurrencyVersion = 3L,
        };

    private static TelegramReceiptJournalLinkRow Copy(
        TelegramReceiptJournalLinkRow source,
        Guid? userId = null,
        string? botKey = null,
        string? chatKey = null,
        string? threadKey = "__KEEP__",
        long? primaryUpdateId = null,
        long? telegramMessageId = null,
        Guid? correlationId = null,
        string? executionState = null,
        string? deliveryState = null,
        DateTimeOffset? leaseUntil = null,
        string? receiptResultJson = "__KEEP__",
        string? commandErrorJson = "__KEEP__",
        string? deliveryFailureCode = "__KEEP__",
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null,
        long? concurrencyVersion = null
    ) =>
        new()
        {
            Id = source.Id,
            UserId = userId ?? source.UserId,
            BotKey = botKey ?? source.BotKey,
            ChatKey = chatKey ?? source.ChatKey,
            ThreadKey = threadKey == "__KEEP__" ? source.ThreadKey : threadKey,
            PrimaryUpdateId = primaryUpdateId ?? source.PrimaryUpdateId,
            TelegramMessageId = telegramMessageId ?? source.TelegramMessageId,
            CorrelationId = correlationId ?? source.CorrelationId,
            ExecutionState = executionState ?? source.ExecutionState,
            DeliveryState = deliveryState ?? source.DeliveryState,
            LeaseUntil = leaseUntil ?? source.LeaseUntil,
            ReceiptResultJson =
                receiptResultJson == "__KEEP__" ? source.ReceiptResultJson : receiptResultJson,
            CommandErrorJson =
                commandErrorJson == "__KEEP__" ? source.CommandErrorJson : commandErrorJson,
            DeliveryFailureCode =
                deliveryFailureCode == "__KEEP__"
                    ? source.DeliveryFailureCode
                    : deliveryFailureCode,
            CreatedAt = createdAt ?? source.CreatedAt,
            UpdatedAt = updatedAt ?? source.UpdatedAt,
            ConcurrencyVersion = concurrencyVersion ?? source.ConcurrencyVersion,
        };
}
