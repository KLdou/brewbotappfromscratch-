using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class TelegramInboxRowConfiguration : IEntityTypeConfiguration<TelegramInboxRow>
{
    public void Configure(EntityTypeBuilder<TelegramInboxRow> builder)
    {
        builder.ToTable(
            "telegram_inbox",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_telegram_inbox_value_bot_key", "btrim(bot_key) <> ''");
                table.HasCheckConstraint(
                    "ck_telegram_inbox_value_status",
                    "status IN ('Received', 'Claimed', 'Processed', 'Rejected', 'Failed')"
                );
                table.HasCheckConstraint("ck_telegram_inbox_value_attempts", "attempts >= 0");
                table.HasCheckConstraint(
                    "ck_telegram_inbox_value_error_code",
                    "btrim(error_code) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_telegram_inbox_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_telegram_inbox");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.BotKey).HasColumnName("bot_key").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.UpdateId).HasColumnName("update_id").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.TelegramUserId)
            .HasColumnName("telegram_user_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.VerifiedUserId)
            .HasColumnName("verified_user_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.ChatId)
            .HasColumnName("chat_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.RawUpdate)
            .HasColumnName("raw_update")
            .HasColumnOrder(7)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.LeaseUntil)
            .HasColumnName("lease_until")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.LeaseOwner)
            .HasColumnName("lease_owner")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.Attempts)
            .HasColumnName("attempts")
            .HasColumnOrder(10)
            .IsRequired()
            .HasDefaultValueSql("0");
        builder
            .Property(x => x.ErrorCode)
            .HasColumnName("error_code")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(14)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.BotKey, x.UpdateId }, "uq_telegram_inbox_delivery")
            .IsUnique()
            .HasDatabaseName("uq_telegram_inbox_delivery");
        builder
            .HasIndex(new[] { "Status", "LeaseUntil", "CreatedAt", "Id" }, "ix_telegram_inbox_work")
            .HasDatabaseName("ix_telegram_inbox_work");
        builder
            .HasIndex(new[] { "VerifiedUserId" }, "ix_telegram_inbox_ref_verified_user_id")
            .HasDatabaseName("ix_telegram_inbox_ref_verified_user_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.TelegramInboxItems)
            .HasForeignKey("VerifiedUserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_telegram_inbox_verified_user_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
