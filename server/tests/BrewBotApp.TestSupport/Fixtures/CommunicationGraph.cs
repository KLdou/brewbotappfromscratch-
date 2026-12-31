using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class CommunicationGraph
{
    private CommunicationGraph(
        AppUserRow user,
        UserIdentityRow identity,
        TelegramInboxRow inbox,
        ConversationRow conversation,
        ConversationMessageRow message,
        ToolExecutionRow tool,
        NotificationRow notification,
        NotificationDeliveryRow delivery,
        NotificationDeliveryItemRow deliveryItem,
        TelegramReplyOutboxRow replyOutbox,
        AiQuotaReservationRow aiQuotaReservation,
        InventoryReceiptJournalRow inventoryReceiptJournal,
        InventoryReceiptJournalUpdateRow inventoryReceiptJournalUpdate
    )
    {
        User = user;
        Identity = identity;
        Inbox = inbox;
        Conversation = conversation;
        Message = message;
        Tool = tool;
        Notification = notification;
        Delivery = delivery;
        DeliveryItem = deliveryItem;
        ReplyOutbox = replyOutbox;
        AiQuotaReservation = aiQuotaReservation;
        InventoryReceiptJournal = inventoryReceiptJournal;
        InventoryReceiptJournalUpdate = inventoryReceiptJournalUpdate;
    }

    public AppUserRow User { get; }
    public UserIdentityRow Identity { get; }
    public TelegramInboxRow Inbox { get; }
    public ConversationRow Conversation { get; }
    public ConversationMessageRow Message { get; }
    public ToolExecutionRow Tool { get; }
    public NotificationRow Notification { get; }
    public NotificationDeliveryRow Delivery { get; }
    public NotificationDeliveryItemRow DeliveryItem { get; }
    public TelegramReplyOutboxRow ReplyOutbox { get; }
    public AiQuotaReservationRow AiQuotaReservation { get; }
    public InventoryReceiptJournalRow InventoryReceiptJournal { get; }
    public InventoryReceiptJournalUpdateRow InventoryReceiptJournalUpdate { get; }

    public static CommunicationGraph Create()
    {
        var userId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var inboxId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var deliveryId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = "Communication fixture",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var identity = new UserIdentityRow
        {
            Id = identityId,
            UserId = userId,
            Provider = "Telegram",
            ExternalUserId = "communication-fixture",
            TelegramChatId = 1_234_567_890,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var inbox = new TelegramInboxRow
        {
            Id = inboxId,
            BotKey = "test-bot",
            UpdateId = 8_000_001,
            TelegramUserId = 1_234_567_890,
            VerifiedUserId = userId,
            ChatId = 1_234_567_890,
            Status = "Processed",
            RawUpdate = JsonDocument.Parse(
                "{\"update_id\":8000001,\"message\":{\"text\":\"hello\"}}"
            ),
            Attempts = 1,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var conversation = new ConversationRow
        {
            Id = conversationId,
            UserId = userId,
            IdentityId = identityId,
            Title = "Round trip conversation",
            Summary = "Brewing question context",
            SummaryAsOf = now,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var message = new ConversationMessageRow
        {
            Id = messageId,
            UserId = userId,
            ConversationId = conversationId,
            InboxId = inboxId,
            Role = "User",
            Kind = "Text",
            Text = "How much Pilsner malt is left?",
            BotKey = "test-bot",
            ChatId = 1_234_567_890,
            TelegramMessageId = 8_000_002,
            CreatedAt = now,
        };
        var tool = new ToolExecutionRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ConversationId = conversationId,
            MessageId = messageId,
            ToolName = "get_inventory",
            Arguments = JsonDocument.Parse("{\"canonicalKey\":\"roundtrip.malt.pilsner\"}"),
            Result = JsonDocument.Parse("{\"amount\":2500,\"unit\":\"g\"}"),
            Status = "Succeeded",
            StartedAt = now,
            FinishedAt = now.AddSeconds(1),
            ExpiresAt = now.AddDays(1),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var notification = new NotificationRow
        {
            Id = notificationId,
            UserId = userId,
            Kind = "Custom",
            DeduplicationKey = "roundtrip-notification-once",
            PlannedAt = now.AddMinutes(5),
            ScheduleGeneration = 1,
            Status = "Pending",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var delivery = new NotificationDeliveryRow
        {
            Id = deliveryId,
            UserId = userId,
            IdentityId = identityId,
            DeliveryKey = "roundtrip-delivery-once",
            Kind = "Single",
            Body = "Check your mash pH",
            Status = "Pending",
            NotBefore = now.AddMinutes(5),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var deliveryItem = new NotificationDeliveryItemRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeliveryId = deliveryId,
            NotificationId = notificationId,
            Position = 0,
            CreatedAt = now,
        };
        var journalId = Guid.NewGuid();
        var replyOutbox = new TelegramReplyOutboxRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MessageId = messageId,
            PlainText = "You have 2500 g of Pilsner malt left.",
            Status = "Pending",
            Attempts = 0,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            ReceiptJournalId = journalId,
        };
        var aiQuotaReservation = new AiQuotaReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CorrelationId = Guid.NewGuid(),
            UsageDay = DateOnly.FromDateTime(now.UtcDateTime),
            Resource = "Tokens",
            ReservedUnits = 120,
            ChargedUnits = 95,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var inventoryReceiptJournal = new InventoryReceiptJournalRow
        {
            Id = journalId,
            UserId = userId,
            BotKey = "test-bot",
            ChatKey = "chat-1234567890",
            ThreadKey = "thread-42",
            PrimaryUpdateId = 8_000_010,
            TelegramMessageId = 8_000_011,
            CorrelationId = Guid.NewGuid(),
            ArgumentsJson = JsonDocument.Parse(
                "{\"originalName\":\"Pilsner Malt\",\"amount\":\"2.500\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":\"Malt\",\"purchasedOn\":\"2026-12-31\"}"
            ),
            IdempotencyKey = $"roundtrip-receipt-{journalId:N}",
            ExecutionState = "Prepared",
            DeliveryState = "NotReady",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var inventoryReceiptJournalUpdate = new InventoryReceiptJournalUpdateRow
        {
            BotKey = "test-bot",
            UpdateId = 8_000_010,
            JournalId = journalId,
            CreatedAt = now,
        };

        return new CommunicationGraph(
            user,
            identity,
            inbox,
            conversation,
            message,
            tool,
            notification,
            delivery,
            deliveryItem,
            replyOutbox,
            aiQuotaReservation,
            inventoryReceiptJournal,
            inventoryReceiptJournalUpdate
        );
    }
}
