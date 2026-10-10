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

public sealed class CanonicalIngredientTagRowConfiguration
    : IEntityTypeConfiguration<CanonicalIngredientTagRow>
{
    public void Configure(EntityTypeBuilder<CanonicalIngredientTagRow> builder)
    {
        builder.ToTable("canonical_ingredient_tag", "brew", table => { });
        builder
            .HasKey(x => new { x.CanonicalIngredientId, x.TagId })
            .HasName("pk_canonical_ingredient_tag");
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(0)
            .IsRequired();
        builder.Property(x => x.TagId).HasColumnName("tag_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(2)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(new[] { "TagId" }, "ix_canonical_ingredient_tag_ref_tag_id")
            .HasDatabaseName("ix_canonical_ingredient_tag_ref_tag_id");
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.CanonicalIngredientTagItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_canonical_ingredient_tag_canonical_ingredient_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<IngredientTagRow>(x => x.IngredientTag)
            .WithMany(x => x.CanonicalIngredientTagItems)
            .HasForeignKey("TagId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_canonical_ingredient_tag_tag_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
