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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.KnowledgeSharing;

public sealed class RecipeShareRowConfiguration : IEntityTypeConfiguration<RecipeShareRow>
{
    public void Configure(EntityTypeBuilder<RecipeShareRow> builder)
    {
        builder.ToTable(
            "recipe_share",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_recipe_share_value_token_digest",
                    "octet_length(token_digest) = 32"
                );
                table.HasCheckConstraint(
                    "ck_recipe_share_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint("ck_recipe_share_expiry", "expires_at > created_at");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_recipe_share");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.RecipeId).HasColumnName("recipe_id").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.TokenDigest)
            .HasColumnName("token_digest")
            .HasColumnOrder(3)
            .HasColumnType("bytea")
            .IsRequired();
        builder
            .Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnOrder(4)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.RevokedAt)
            .HasColumnName("revoked_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.RecipeVersionId)
            .HasColumnName("recipe_version_id")
            .HasColumnOrder(6)
            .IsRequired();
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
            .HasIndex(x => new { x.UserId, x.Id }, "uq_recipe_share_owner")
            .IsUnique()
            .HasDatabaseName("uq_recipe_share_owner");
        builder
            .HasIndex(x => x.TokenDigest, "uq_recipe_share_token")
            .IsUnique()
            .HasDatabaseName("uq_recipe_share_token");
        builder
            .HasIndex(new[] { "UserId", "RecipeId" }, "ix_recipe_share_ref_user_id_recipe_id")
            .HasDatabaseName("ix_recipe_share_ref_user_id_recipe_id");
        builder
            .HasIndex(
                new[] { "UserId", "RecipeId", "RecipeVersionId" },
                "ix_recipe_share_ref_user_id_recipe_id_recipe_version_id"
            )
            .HasDatabaseName("ix_recipe_share_ref_user_id_recipe_id_recipe_version_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.RecipeShareItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_share_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeRow>(x => x.Recipe)
            .WithMany(x => x.RecipeShareItems)
            .HasForeignKey("UserId", "RecipeId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_recipe_share_user_id_recipe_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.RecipeShareItems)
            .HasForeignKey("UserId", "RecipeId", "RecipeVersionId")
            .HasPrincipalKey("UserId", "RecipeId", "Id")
            .HasConstraintName("fk_recipe_share_user_id_recipe_id_recipe_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
