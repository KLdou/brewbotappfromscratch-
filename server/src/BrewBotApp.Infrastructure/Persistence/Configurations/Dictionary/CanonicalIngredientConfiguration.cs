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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Dictionary;

public sealed class CanonicalIngredientRowConfiguration
    : IEntityTypeConfiguration<CanonicalIngredientRow>
{
    public void Configure(EntityTypeBuilder<CanonicalIngredientRow> builder)
    {
        builder.ToTable(
            "canonical_ingredient",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_value_canonical_key",
                    "btrim(canonical_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_value_kind",
                    "kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint("ck_canonical_ingredient_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_value_description",
                    "btrim(description) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_stock_mode",
                    "default_stock_mode IN ('Tracked', 'AssumedAvailable')"
                );
                table.HasCheckConstraint(
                    "ck_canonical_ingredient_not_self",
                    "parent_id IS NULL OR parent_id <> id"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_canonical_ingredient");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.CanonicalKey)
            .HasColumnName("canonical_key")
            .HasColumnOrder(1)
            .HasMaxLength(100)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(2)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ParentId)
            .HasColumnName("parent_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.Aliases)
            .HasColumnName("aliases")
            .HasColumnOrder(5)
            .HasColumnType("text[]")
            .IsRequired()
            .HasDefaultValueSql("'{}'::text[]");
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnOrder(7)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(10)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.DefaultStockMode)
            .HasColumnName("default_stock_mode")
            .HasColumnOrder(11)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Tracked'");
        builder
            .HasIndex(x => x.CanonicalKey, "uq_canonical_ingredient_key")
            .IsUnique()
            .HasDatabaseName("uq_canonical_ingredient_key");
        builder
            .HasIndex(new[] { "Aliases" }, "ix_canonical_ingredient_aliases")
            .HasDatabaseName("ix_canonical_ingredient_aliases")
            .HasMethod("gin");
        builder
            .HasIndex(new[] { "ParentId" }, "ix_canonical_ingredient_ref_parent_id")
            .HasDatabaseName("ix_canonical_ingredient_ref_parent_id");
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.CanonicalIngredientItems)
            .HasForeignKey("ParentId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_canonical_ingredient_parent_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
