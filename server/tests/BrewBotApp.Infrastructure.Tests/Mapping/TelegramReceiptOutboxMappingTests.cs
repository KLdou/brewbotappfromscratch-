using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class TelegramReceiptOutboxMappingTests
{
    [Fact]
    public void Outbox_and_journal_map_optional_same_owner_receipt_link_alternate_key_and_unique_filter()
    {
        var model = BuildDesignModel();

        var outbox = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew" && entity.GetTableName() == "telegram_reply_outbox"
        );
        var outboxStore = StoreObjectIdentifier.Table("telegram_reply_outbox", "brew");

        var receiptJournalProperty = outbox
            .GetProperties()
            .SingleOrDefault(property =>
                property.GetColumnName(outboxStore) == "receipt_journal_id"
            );
        Assert.NotNull(receiptJournalProperty);
        Assert.False(receiptJournalProperty.IsShadowProperty());
        Assert.Equal(12, receiptJournalProperty.GetColumnOrder(outboxStore));
        Assert.Equal("uuid", receiptJournalProperty.GetColumnType(), ignoreCase: true);
        Assert.True(receiptJournalProperty.IsNullable);
        Assert.Null(receiptJournalProperty.GetDefaultValueSql());

        var journal = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew" && entity.GetTableName() == "inventory_receipt_journal"
        );
        var journalStore = StoreObjectIdentifier.Table("inventory_receipt_journal", "brew");

        var ownerKey = journal
            .GetKeys()
            .SingleOrDefault(key =>
                !key.IsPrimaryKey() && key.GetName() == "uq_inventory_receipt_journal_owner"
            );
        Assert.NotNull(ownerKey);
        Assert.Equal(
            ["user_id", "id"],
            ownerKey.Properties.Select(property => property.GetColumnName(journalStore))
        );
        Assert.DoesNotContain(
            journal.GetIndexes(),
            index => index.GetDatabaseName() == "uq_inventory_receipt_journal_owner"
        );

        var receiptFk = outbox
            .GetForeignKeys()
            .SingleOrDefault(fk =>
                fk.GetConstraintName() == "fk_telegram_reply_outbox_user_id_receipt_journal_id"
            );
        Assert.NotNull(receiptFk);
        Assert.Equal("inventory_receipt_journal", receiptFk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, receiptFk.DeleteBehavior);
        Assert.False(receiptFk.IsRequired);
        Assert.False(receiptFk.IsUnique);
        Assert.Equal(
            ["user_id", "receipt_journal_id"],
            receiptFk.Properties.Select(property => property.GetColumnName(outboxStore))
        );
        Assert.Equal(
            ["user_id", "id"],
            receiptFk.PrincipalKey.Properties.Select(property =>
                property.GetColumnName(journalStore)
            )
        );
        Assert.Equal("InventoryReceiptJournal", receiptFk.DependentToPrincipal?.Name);
        Assert.Equal("TelegramReplyOutboxItems", receiptFk.PrincipalToDependent?.Name);

        var uniqueIndex = outbox
            .GetIndexes()
            .SingleOrDefault(index =>
                index.GetDatabaseName() == "ix_telegram_reply_outbox_receipt_journal"
            );
        Assert.NotNull(uniqueIndex);
        Assert.True(uniqueIndex.IsUnique);
        Assert.Equal("receipt_journal_id IS NOT NULL", uniqueIndex.GetFilter());
        Assert.Equal(
            ["receipt_journal_id"],
            uniqueIndex.Properties.Select(property => property.GetColumnName(outboxStore))
        );

        var fkIndex = outbox
            .GetIndexes()
            .SingleOrDefault(index =>
                index.GetDatabaseName() == "ix_telegram_reply_outbox_ref_user_id_receipt_journal_id"
            );
        Assert.NotNull(fkIndex);
        Assert.False(fkIndex.IsUnique);
        Assert.Null(fkIndex.GetFilter());
        Assert.Equal(
            ["user_id", "receipt_journal_id"],
            fkIndex.Properties.Select(property => property.GetColumnName(outboxStore))
        );
    }

    private static IModel BuildDesignModel()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
            .Options;

        using var context = new BrewBotDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }
}
