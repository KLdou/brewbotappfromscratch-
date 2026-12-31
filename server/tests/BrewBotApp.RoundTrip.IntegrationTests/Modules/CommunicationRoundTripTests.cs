using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class CommunicationRoundTripTests
{
    [Fact]
    public async Task Conversation_and_delivery_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = CommunicationGraph.Create();
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                (_, _) =>
                {
                    write.AppUsers.Add(graph.User);
                    write.Set<UserIdentityRow>().Add(graph.Identity);
                    write.Set<TelegramInboxRow>().Add(graph.Inbox);
                    write.Set<ConversationRow>().Add(graph.Conversation);
                    write.Set<ConversationMessageRow>().Add(graph.Message);
                    write.Set<ToolExecutionRow>().Add(graph.Tool);
                    write.Set<NotificationRow>().Add(graph.Notification);
                    write.Set<NotificationDeliveryRow>().Add(graph.Delivery);
                    write.Set<NotificationDeliveryItemRow>().Add(graph.DeliveryItem);
                    write.Set<TelegramReplyOutboxRow>().Add(graph.ReplyOutbox);
                    write.Set<AiQuotaReservationRow>().Add(graph.AiQuotaReservation);
                    write.Set<InventoryReceiptJournalRow>().Add(graph.InventoryReceiptJournal);
                    write
                        .Set<InventoryReceiptJournalUpdateRow>()
                        .Add(graph.InventoryReceiptJournalUpdate);
                    return Task.FromResult<object?>(null);
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var conversation = await read.Set<ConversationRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.UserIdentity)
            .Include(row => row.ConversationMessageItems)
                .ThenInclude(message => message.TelegramInbox)
            .Include(row => row.ToolExecutionItems)
            .SingleAsync(row => row.Id == graph.Conversation.Id);
        Assert.Equal(graph.Identity.ExternalUserId, conversation.UserIdentity.ExternalUserId);
        Assert.Equal(graph.Message.Id, conversation.ConversationMessageItems.Single().Id);
        Assert.Equal(
            8_000_001,
            conversation.ConversationMessageItems.Single().TelegramInbox!.UpdateId
        );
        Assert.Equal("get_inventory", conversation.ToolExecutionItems.Single().ToolName);
        Assert.Equal(
            2_500,
            conversation
                .ToolExecutionItems.Single()
                .Result!.RootElement.GetProperty("amount")
                .GetInt32()
        );
        var inbox = await read.Set<TelegramInboxRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Inbox.Id);
        Assert.Equal("Processed", inbox.Status);
        Assert.Equal(
            "hello",
            inbox.RawUpdate!.RootElement.GetProperty("message").GetProperty("text").GetString()
        );
        var message = await read.Set<ConversationMessageRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Message.Id);
        Assert.Equal(graph.Inbox.Id, message.InboxId);
        Assert.Equal("How much Pilsner malt is left?", message.Text);
        var notification = await read.Set<NotificationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Notification.Id);
        Assert.Equal("Custom", notification.Kind);
        Assert.Equal("Pending", notification.Status);
        var delivery = await read.Set<NotificationDeliveryRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.NotificationDeliveryItemItems)
            .SingleAsync(row => row.Id == graph.Delivery.Id);
        Assert.Equal("Pending", delivery.Status);
        Assert.Equal(
            graph.Notification.Id,
            delivery.NotificationDeliveryItemItems.Single().NotificationId
        );
        var deliveryItem = await read.Set<NotificationDeliveryItemRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.DeliveryItem.Id);
        Assert.Equal(0, deliveryItem.Position);
        var replyOutbox = await read.Set<TelegramReplyOutboxRow>()
            .AsNoTracking()
            .Include(row => row.ConversationMessage)
            .Include(row => row.InventoryReceiptJournal)
            .SingleAsync(row => row.Id == graph.ReplyOutbox.Id);
        Assert.Equal(graph.User.Id, replyOutbox.UserId);
        Assert.Equal(graph.Message.Id, replyOutbox.MessageId);
        Assert.Equal(graph.Message.Id, replyOutbox.ConversationMessage.Id);
        Assert.Equal(graph.InventoryReceiptJournal.Id, replyOutbox.ReceiptJournalId);
        Assert.NotNull(replyOutbox.InventoryReceiptJournal);
        Assert.Equal(graph.InventoryReceiptJournal.Id, replyOutbox.InventoryReceiptJournal.Id);
        Assert.Equal("You have 2500 g of Pilsner malt left.", replyOutbox.PlainText);
        Assert.Equal("Pending", replyOutbox.Status);
        Assert.Equal(0, replyOutbox.Attempts);
        Assert.Null(replyOutbox.LeaseToken);
        Assert.Null(replyOutbox.LeaseUntil);
        Assert.Null(replyOutbox.SentTelegramMessageId);
        Assert.Equal(1L, replyOutbox.ConcurrencyVersion);
        var quotaReservation = await read.Set<AiQuotaReservationRow>()
            .AsNoTracking()
            .Include(row => row.AppUser)
            .SingleAsync(row => row.Id == graph.AiQuotaReservation.Id);
        Assert.Equal(graph.User.Id, quotaReservation.UserId);
        Assert.Equal(graph.User.Id, quotaReservation.AppUser.Id);
        Assert.Equal(graph.AiQuotaReservation.CorrelationId, quotaReservation.CorrelationId);
        Assert.Equal(graph.AiQuotaReservation.UsageDay, quotaReservation.UsageDay);
        Assert.Equal("Tokens", quotaReservation.Resource);
        Assert.Equal(120, quotaReservation.ReservedUnits);
        Assert.Equal(95L, quotaReservation.ChargedUnits);
        Assert.Equal(1L, quotaReservation.ConcurrencyVersion);
        var journal = await read.Set<InventoryReceiptJournalRow>()
            .AsNoTracking()
            .Include(row => row.AppUser)
            .Include(row => row.InventoryReceiptJournalUpdateItems)
            .SingleAsync(row => row.Id == graph.InventoryReceiptJournal.Id);
        Assert.Equal(graph.User.Id, journal.UserId);
        Assert.Equal(graph.User.Id, journal.AppUser.Id);
        Assert.Equal("test-bot", journal.BotKey);
        Assert.Equal("chat-1234567890", journal.ChatKey);
        Assert.Equal("thread-42", journal.ThreadKey);
        Assert.Equal(8_000_010, journal.PrimaryUpdateId);
        Assert.Equal(8_000_011, journal.TelegramMessageId);
        Assert.Equal("Prepared", journal.ExecutionState);
        Assert.Equal("NotReady", journal.DeliveryState);
        Assert.Equal(1L, journal.ConcurrencyVersion);
        Assert.Equal("2.500", journal.ArgumentsJson.RootElement.GetProperty("amount").GetString());
        var journalUpdate = Assert.Single(journal.InventoryReceiptJournalUpdateItems);
        Assert.Equal("test-bot", journalUpdate.BotKey);
        Assert.Equal(8_000_010, journalUpdate.UpdateId);
        Assert.Equal(journal.Id, journalUpdate.JournalId);
    }
}
