using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class TelegramReplyOutboxRowConfiguration
    : IEntityTypeConfiguration<TelegramReplyOutboxRow>
{
    public void Configure(EntityTypeBuilder<TelegramReplyOutboxRow> builder)
    {
        builder.ToTable(
            "telegram_reply_outbox",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_value_plain_text",
                    "btrim(plain_text) <> '' AND char_length(plain_text) <= 4096"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_value_status",
                    "status IN ('Pending', 'Claimed', 'Sent', 'Suppressed')"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_value_attempts",
                    "attempts >= 0"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_timestamps",
                    "updated_at >= created_at"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_attempts_by_status",
                    "status = 'Pending' OR attempts >= 1"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_lease_state",
                    "(status = 'Claimed' AND lease_token IS NOT NULL AND lease_token <> '00000000-0000-0000-0000-000000000000'::uuid AND lease_until IS NOT NULL AND lease_until > updated_at) OR (status <> 'Claimed' AND lease_token IS NULL AND lease_until IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_telegram_reply_outbox_sent_message_id",
                    "(status = 'Sent' AND sent_telegram_message_id IS NOT NULL AND sent_telegram_message_id > 0) OR (status <> 'Sent' AND sent_telegram_message_id IS NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_telegram_reply_outbox");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.MessageId)
            .HasColumnName("message_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.PlainText)
            .HasColumnName("plain_text")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.Attempts)
            .HasColumnName("attempts")
            .HasColumnOrder(5)
            .IsRequired()
            .HasDefaultValueSql("0");
        builder
            .Property(x => x.LeaseToken)
            .HasColumnName("lease_token")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.LeaseUntil)
            .HasColumnName("lease_until")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.SentTelegramMessageId)
            .HasColumnName("sent_telegram_message_id")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(11)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ReceiptJournalId)
            .HasColumnName("receipt_journal_id")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_telegram_reply_outbox_owner")
            .IsUnique()
            .HasDatabaseName("uq_telegram_reply_outbox_owner");
        builder
            .HasIndex(x => x.MessageId, "uq_telegram_reply_outbox_message")
            .IsUnique()
            .HasDatabaseName("uq_telegram_reply_outbox_message");
        builder
            .HasIndex(
                new[] { "Status", "LeaseUntil", "CreatedAt", "Id" },
                "ix_telegram_reply_outbox_work"
            )
            .HasDatabaseName("ix_telegram_reply_outbox_work");
        builder
            .HasIndex(new[] { "ReceiptJournalId" }, "ix_telegram_reply_outbox_receipt_journal")
            .HasDatabaseName("ix_telegram_reply_outbox_receipt_journal")
            .IsUnique()
            .HasFilter("receipt_journal_id IS NOT NULL");
        builder
            .HasIndex(
                new[] { "UserId", "ReceiptJournalId" },
                "ix_telegram_reply_outbox_ref_user_id_receipt_journal_id"
            )
            .HasDatabaseName("ix_telegram_reply_outbox_ref_user_id_receipt_journal_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.TelegramReplyOutboxItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_telegram_reply_outbox_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationMessageRow>(x => x.ConversationMessage)
            .WithMany(x => x.TelegramReplyOutboxItems)
            .HasForeignKey("UserId", "MessageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_telegram_reply_outbox_user_id_message_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryReceiptJournalRow>(x => x.InventoryReceiptJournal)
            .WithMany(x => x.TelegramReplyOutboxItems)
            .HasForeignKey("UserId", "ReceiptJournalId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_telegram_reply_outbox_user_id_receipt_journal_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
