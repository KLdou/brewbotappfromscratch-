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

public sealed class NotificationDeliveryItemRowConfiguration
    : IEntityTypeConfiguration<NotificationDeliveryItemRow>
{
    public void Configure(EntityTypeBuilder<NotificationDeliveryItemRow> builder)
    {
        builder.ToTable(
            "notification_delivery_item",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_notification_delivery_item_value_position",
                    "position >= 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_notification_delivery_item");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.DeliveryId)
            .HasColumnName("delivery_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.NotificationId)
            .HasColumnName("notification_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_notification_delivery_item_owner")
            .IsUnique()
            .HasDatabaseName("uq_notification_delivery_item_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.DeliveryId,
                    x.NotificationId,
                },
                "uq_notification_delivery_item_pair"
            )
            .IsUnique()
            .HasDatabaseName("uq_notification_delivery_item_pair");
        builder
            .HasIndex(
                new[] { "UserId", "NotificationId" },
                "ix_notification_delivery_item_ref_user_id_notification_id"
            )
            .HasDatabaseName("ix_notification_delivery_item_ref_user_id_notification_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.NotificationDeliveryItemItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_notification_delivery_item_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<NotificationDeliveryRow>(x => x.NotificationDelivery)
            .WithMany(x => x.NotificationDeliveryItemItems)
            .HasForeignKey("UserId", "DeliveryId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_notification_delivery_item_user_id_delivery_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<NotificationRow>(x => x.Notification)
            .WithMany(x => x.NotificationDeliveryItemItems)
            .HasForeignKey("UserId", "NotificationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_notification_delivery_item_user_id_notification_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
