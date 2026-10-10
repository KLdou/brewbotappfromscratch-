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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.RecipesPlans;

public sealed class RecipeRowConfiguration : IEntityTypeConfiguration<RecipeRow>
{
    public void Configure(EntityTypeBuilder<RecipeRow> builder)
    {
        builder.ToTable(
            "recipe",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_recipe_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint("ck_recipe_value_state", "state IN ('Proposed', 'Saved')");
                table.HasCheckConstraint(
                    "ck_recipe_value_visibility",
                    "visibility IN ('Private', 'Unlisted', 'Public')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_value_internal_notes",
                    "btrim(internal_notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_value_public_notes",
                    "btrim(public_notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_recipe_saved_current",
                    "state <> 'Saved' OR current_version_id IS NOT NULL"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_recipe");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.State)
            .HasColumnName("state")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.Visibility)
            .HasColumnName("visibility")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Private'");
        builder
            .Property(x => x.CurrentVersionId)
            .HasColumnName("current_version_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.CopiedFromRecipeId)
            .HasColumnName("copied_from_recipe_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.InternalNotes)
            .HasColumnName("internal_notes")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.PublicNotes)
            .HasColumnName("public_notes")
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
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_recipe_owner");
        builder
            .HasIndex(new[] { "UserId", "UpdatedAt", "Id" }, "ix_recipe_viewer")
            .HasDatabaseName("ix_recipe_viewer")
            .HasFilter("archived_at IS NULL")
            .IsDescending(false, true, false);
        builder
            .HasIndex(new[] { "CopiedFromRecipeId" }, "ix_recipe_ref_copied_from_recipe_id")
            .HasDatabaseName("ix_recipe_ref_copied_from_recipe_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.RecipeItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeRow>(x => x.Recipe)
            .WithMany(x => x.RecipeItems)
            .HasForeignKey("CopiedFromRecipeId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_copied_from_recipe_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.RecipeItems)
            .HasForeignKey("UserId", "Id", "CurrentVersionId")
            .HasPrincipalKey("UserId", "RecipeId", "Id")
            .HasConstraintName("fk_recipe_user_id_id_current_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
