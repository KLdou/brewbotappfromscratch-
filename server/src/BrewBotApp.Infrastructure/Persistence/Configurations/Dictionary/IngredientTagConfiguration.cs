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

public sealed class IngredientTagRowConfiguration : IEntityTypeConfiguration<IngredientTagRow>
{
    public void Configure(EntityTypeBuilder<IngredientTagRow> builder)
    {
        builder.ToTable(
            "ingredient_tag",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_ingredient_tag_value_key", "btrim(key) <> ''");
                table.HasCheckConstraint("ck_ingredient_tag_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_ingredient_tag_value_category",
                    "btrim(category) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_ingredient_tag_value_description",
                    "btrim(description) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_ingredient_tag_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_ingredient_tag");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.Key)
            .HasColumnName("key")
            .HasColumnOrder(1)
            .HasMaxLength(100)
            .IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.Category)
            .HasColumnName("category")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(7)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => x.Key, "uq_ingredient_tag_key")
            .IsUnique()
            .HasDatabaseName("uq_ingredient_tag_key");
    }
}
