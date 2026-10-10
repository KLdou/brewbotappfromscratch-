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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Inventory;

public sealed class InventoryValuationRowConfiguration
    : IEntityTypeConfiguration<InventoryValuationRow>
{
    public void Configure(EntityTypeBuilder<InventoryValuationRow> builder)
    {
        builder.ToTable(
            "inventory_valuation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_valuation_value_price",
                    "price <> 'NaN'::numeric AND price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_valuation_value_currency",
                    "currency ~ '^[A-Z]{3}$'"
                );
                table.HasCheckConstraint(
                    "ck_inventory_valuation_value_basis_amount",
                    "basis_amount <> 'NaN'::numeric AND basis_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_valuation_value_basis_unit",
                    "basis_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_valuation_value_source",
                    "btrim(source) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_inventory_valuation_basis_positive",
                    "basis_amount > 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_inventory_valuation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Price)
            .HasColumnName("price")
            .HasColumnOrder(3)
            .HasPrecision(18, 4)
            .IsRequired();
        builder
            .Property(x => x.Currency)
            .HasColumnName("currency")
            .HasColumnOrder(4)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired();
        builder
            .Property(x => x.BasisAmount)
            .HasColumnName("basis_amount")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.BasisUnit)
            .HasColumnName("basis_unit")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Source).HasColumnName("source").HasColumnOrder(7).IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(8)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_inventory_valuation_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.InventoryItemId,
                x.Id,
            })
            .HasName("uq_inventory_valuation_anchor_user_id_inventory_item_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_inventory_valuation_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_inventory_valuation_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryValuationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_valuation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.InventoryValuationItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_valuation_user_id_inventory_item_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.InventoryValuationItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_valuation_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
