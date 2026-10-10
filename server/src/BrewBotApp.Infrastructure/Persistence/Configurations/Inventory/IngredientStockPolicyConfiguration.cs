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

public sealed class IngredientStockPolicyRowConfiguration
    : IEntityTypeConfiguration<IngredientStockPolicyRow>
{
    public void Configure(EntityTypeBuilder<IngredientStockPolicyRow> builder)
    {
        builder.ToTable(
            "ingredient_stock_policy",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_ingredient_stock_policy_value_mode",
                    "mode IN ('Tracked', 'AssumedAvailable')"
                );
                table.HasCheckConstraint(
                    "ck_ingredient_stock_policy_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_ingredient_stock_policy");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Mode)
            .HasColumnName("mode")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(4)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(6)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_ingredient_stock_policy_owner")
            .IsUnique()
            .HasDatabaseName("uq_ingredient_stock_policy_owner");
        builder
            .HasIndex(
                x => new { x.UserId, x.CanonicalIngredientId },
                "uq_ingredient_stock_policy_ingredient"
            )
            .IsUnique()
            .HasDatabaseName("uq_ingredient_stock_policy_ingredient");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_ingredient_stock_policy_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_ingredient_stock_policy_ref_canonical_ingredient_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.IngredientStockPolicyItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_ingredient_stock_policy_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.IngredientStockPolicyItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_ingredient_stock_policy_canonical_ingredient_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
