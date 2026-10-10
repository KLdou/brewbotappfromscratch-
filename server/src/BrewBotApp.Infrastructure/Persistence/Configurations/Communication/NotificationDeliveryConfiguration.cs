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

public sealed class NotificationDeliveryRowConfiguration
    : IEntityTypeConfiguration<NotificationDeliveryRow>
{
    public void Configure(EntityTypeBuilder<NotificationDeliveryRow> builder)
    {
        builder.ToTable(
            "notification_delivery",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_delivery_key",
                    "btrim(delivery_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_kind",
                    "kind IN ('Single', 'CatchUp')"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_body",
                    "btrim(body) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_status",
                    "status IN ('Pending', 'InFlight', 'Retry', 'Sent', 'Failed', 'Cancelled')"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_attempts",
                    "attempts >= 0"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_error_code",
                    "btrim(error_code) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_notification_delivery_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_notification_delivery");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.IdentityId)
            .HasColumnName("identity_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.DeliveryKey)
            .HasColumnName("delivery_key")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Body).HasColumnName("body").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.NotBefore)
            .HasColumnName("not_before")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.SentAt)
            .HasColumnName("sent_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.TelegramMessageId)
            .HasColumnName("telegram_message_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.LeaseUntil)
            .HasColumnName("lease_until")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.LeaseOwner)
            .HasColumnName("lease_owner")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.Attempts)
            .HasColumnName("attempts")
            .HasColumnOrder(12)
            .IsRequired()
            .HasDefaultValueSql("0");
        builder
            .Property(x => x.ErrorCode)
            .HasColumnName("error_code")
            .HasColumnOrder(13)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(16)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_notification_delivery_owner");
        builder
            .HasIndex(x => new { x.UserId, x.DeliveryKey }, "uq_notification_delivery_logical")
            .IsUnique()
            .HasDatabaseName("uq_notification_delivery_logical");
        builder
            .HasIndex(new[] { "NotBefore", "Id" }, "ix_notification_delivery_work")
            .HasDatabaseName("ix_notification_delivery_work")
            .HasFilter("status IN ('Pending', 'Retry', 'InFlight')");
        builder
            .HasIndex(
                new[] { "UserId", "IdentityId" },
                "ix_notification_delivery_ref_user_id_identity_id"
            )
            .HasDatabaseName("ix_notification_delivery_ref_user_id_identity_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.NotificationDeliveryItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_notification_delivery_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<UserIdentityRow>(x => x.UserIdentity)
            .WithMany(x => x.NotificationDeliveryItems)
            .HasForeignKey("UserId", "IdentityId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_notification_delivery_user_id_identity_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
