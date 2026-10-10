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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Brewing;

public sealed class BrewIngredientUsageRowConfiguration
    : IEntityTypeConfiguration<BrewIngredientUsageRow>
{
    public void Configure(EntityTypeBuilder<BrewIngredientUsageRow> builder)
    {
        builder.ToTable(
            "brew_ingredient_usage",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_ingredient_usage_value_stock_mode",
                    "stock_mode IN ('Tracked', 'AssumedAvailable')"
                );
                table.HasCheckConstraint(
                    "ck_brew_ingredient_usage_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_ingredient_usage_tracking",
                    "(stock_mode = 'Tracked') = (inventory_item_id IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_ingredient_usage");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.PlanIngredientId)
            .HasColumnName("plan_ingredient_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.StockMode)
            .HasColumnName("stock_mode")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CurrentRevisionId)
            .HasColumnName("current_revision_id")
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
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(12)
            .IsRequired();
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_brew_ingredient_usage_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.InventoryItemId,
                    x.Id,
                },
                "uq_brew_ingredient_usage_anchor_user_id_inventory_item_id_id"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_ingredient_usage_anchor_user_id_inventory_item_id_id");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_brew_ingredient_usage_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_brew_ingredient_usage_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_brew_ingredient_usage_ref_canonical_ingredient_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId" },
                "ix_brew_ingredient_usage_ref_user_id_brew_plan_id__ca72803e3ad9"
            )
            .HasDatabaseName("ix_brew_ingredient_usage_ref_user_id_brew_plan_id__ca72803e3ad9");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "PlanIngredientId" },
                "ix_brew_ingredient_usage_ref_user_id_brew_plan_id__d59c6196197d"
            )
            .HasDatabaseName("ix_brew_ingredient_usage_ref_user_id_brew_plan_id__d59c6196197d");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_ingredient_usage_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_ingredient_usage_user_id_inventory_item_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_ingredient_usage_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_ingredient_usage_user_id_brew_plan_id_plan_655ce8d24388")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanIngredientRow>(x => x.BrewPlanIngredient)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "PlanIngredientId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_ingredient_usage_user_id_brew_plan_id_plan_e2d6ac20b527")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewUsageRevisionRow>(x => x.BrewUsageRevision)
            .WithMany(x => x.BrewIngredientUsageItems)
            .HasForeignKey("UserId", "Id", "CurrentRevisionId")
            .HasPrincipalKey("UserId", "UsageId", "Id")
            .HasConstraintName("fk_brew_ingredient_usage_user_id_id_current_revision_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
