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

public sealed class InventoryReservationRowConfiguration
    : IEntityTypeConfiguration<InventoryReservationRow>
{
    public void Configure(EntityTypeBuilder<InventoryReservationRow> builder)
    {
        builder.ToTable(
            "inventory_reservation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_required_amount",
                    "required_amount <> 'NaN'::numeric AND required_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_required_unit",
                    "required_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_fulfilled_amount",
                    "fulfilled_amount <> 'NaN'::numeric AND fulfilled_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_reserved_amount",
                    "reserved_amount <> 'NaN'::numeric AND reserved_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_status",
                    "status IN ('Active', 'Fulfilled', 'Released', 'Cancelled')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_identity",
                    "canonical_ingredient_id IS NOT NULL OR inventory_item_id IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_accounting",
                    "fulfilled_amount + reserved_amount <= required_amount"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_inactive",
                    "status = 'Active' OR reserved_amount = 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_required_count",
                    "required_unit <> 'each' OR required_amount = trunc(required_amount)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_count",
                    "required_unit <> 'each' OR (fulfilled_amount = trunc(fulfilled_amount) AND reserved_amount = trunc(reserved_amount))"
                );
                table.HasCheckConstraint(
                    "ck_inventory_reservation_positive_quantity",
                    "required_amount > 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_inventory_reservation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.PlanIngredientId)
            .HasColumnName("plan_ingredient_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.RequiredAmount)
            .HasColumnName("required_amount")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.RequiredUnit)
            .HasColumnName("required_unit")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.FulfilledAmount)
            .HasColumnName("fulfilled_amount")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.ReservedAmount)
            .HasColumnName("reserved_amount")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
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
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(15)
            .IsRequired();
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_inventory_reservation_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewPlanId,
                    x.PlanIngredientId,
                },
                "uq_inventory_reservation_ingredient"
            )
            .IsUnique()
            .HasDatabaseName("uq_inventory_reservation_ingredient");
        builder
            .HasIndex(
                new[] { "UserId", "CanonicalIngredientId", "RequiredUnit", "BrewPlanId" },
                "ix_inventory_reservation_active_requirement"
            )
            .HasDatabaseName("ix_inventory_reservation_active_requirement")
            .HasFilter("status = 'Active'");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId" },
                "ix_inventory_reservation_active_package"
            )
            .HasDatabaseName("ix_inventory_reservation_active_package")
            .HasFilter("status = 'Active' AND inventory_item_id IS NOT NULL");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_inventory_reservation_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_inventory_reservation_ref_canonical_ingredient_id");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId" },
                "ix_inventory_reservation_ref_user_id_inventory_item_id"
            )
            .HasDatabaseName("ix_inventory_reservation_ref_user_id_inventory_item_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId" },
                "ix_inventory_reservation_ref_user_id_brew_plan_id__b9eb6bf119b6"
            )
            .HasDatabaseName("ix_inventory_reservation_ref_user_id_brew_plan_id__b9eb6bf119b6");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryReservationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_reservation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.InventoryReservationItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_reservation_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.InventoryReservationItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_reservation_user_id_inventory_item_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.InventoryReservationItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_inventory_reservation_user_id_brew_plan_id_plan_revision_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanIngredientRow>(x => x.BrewPlanIngredient)
            .WithMany(x => x.InventoryReservationItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "PlanIngredientId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_inventory_reservation_user_id_brew_plan_id_plan_e84eb1875763")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
