using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class InventoryReceiptJournalUpdateRowConfiguration
    : IEntityTypeConfiguration<InventoryReceiptJournalUpdateRow>
{
    public void Configure(EntityTypeBuilder<InventoryReceiptJournalUpdateRow> builder)
    {
        builder.ToTable(
            "inventory_receipt_journal_update",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_update_value_bot_key",
                    "btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_update_value_update_id",
                    "update_id > 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_update_value_journal_id",
                    "journal_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
            }
        );

        builder
            .HasKey(x => new { x.BotKey, x.UpdateId })
            .HasName("pk_inventory_receipt_journal_update");

        builder.Property(x => x.BotKey).HasColumnName("bot_key").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UpdateId).HasColumnName("update_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.JournalId)
            .HasColumnName("journal_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(3)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder
            .HasIndex(
                x => new { x.BotKey, x.JournalId },
                "ix_inventory_receipt_journal_update_journal"
            )
            .HasDatabaseName("ix_inventory_receipt_journal_update_journal");

        builder
            .HasOne<InventoryReceiptJournalRow>(x => x.InventoryReceiptJournal)
            .WithMany(x => x.InventoryReceiptJournalUpdateItems)
            .HasForeignKey("BotKey", "JournalId")
            .HasPrincipalKey("BotKey", "Id")
            .HasConstraintName("fk_inventory_receipt_journal_update_journal")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
