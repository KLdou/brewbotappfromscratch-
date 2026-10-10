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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Stores;

public sealed class StoreDeliveryRuleRowConfiguration
    : IEntityTypeConfiguration<StoreDeliveryRuleRow>
{
    public void Configure(EntityTypeBuilder<StoreDeliveryRuleRow> builder)
    {
        builder.ToTable(
            "store_delivery_rule",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_value_subtotal_from",
                    "subtotal_from <> 'NaN'::numeric AND subtotal_from >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_value_subtotal_to",
                    "subtotal_to <> 'NaN'::numeric AND subtotal_to >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_value_delivery_price",
                    "delivery_price <> 'NaN'::numeric AND delivery_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_value_currency",
                    "currency ~ '^[A-Z]{3}$'"
                );
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_store_delivery_rule_range",
                    "subtotal_to IS NULL OR subtotal_to > subtotal_from"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_store_delivery_rule");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.StoreId).HasColumnName("store_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.SubtotalFrom)
            .HasColumnName("subtotal_from")
            .HasColumnOrder(2)
            .HasPrecision(18, 4)
            .IsRequired();
        builder
            .Property(x => x.SubtotalTo)
            .HasColumnName("subtotal_to")
            .HasColumnOrder(3)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.DeliveryPrice)
            .HasColumnName("delivery_price")
            .HasColumnOrder(4)
            .HasPrecision(18, 4)
            .IsRequired();
        builder
            .Property(x => x.Currency)
            .HasColumnName("currency")
            .HasColumnOrder(5)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired();
        builder
            .Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnOrder(6)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(9)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(new[] { "StoreId" }, "ix_store_delivery_rule_ref_store_id")
            .HasDatabaseName("ix_store_delivery_rule_ref_store_id");
        builder
            .HasOne<StoreRow>(x => x.Store)
            .WithMany(x => x.StoreDeliveryRuleItems)
            .HasForeignKey("StoreId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_store_delivery_rule_store_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
