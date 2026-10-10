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

public sealed class AssetRowConfiguration : IEntityTypeConfiguration<AssetRow>
{
    public void Configure(EntityTypeBuilder<AssetRow> builder)
    {
        builder.ToTable(
            "asset",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_asset_value_storage_key", "btrim(storage_key) <> ''");
                table.HasCheckConstraint(
                    "ck_asset_value_kind",
                    "kind IN ('Label', 'Qr', 'BrewImage', 'Other')"
                );
                table.HasCheckConstraint("ck_asset_value_mime_type", "btrim(mime_type) <> ''");
                table.HasCheckConstraint("ck_asset_value_size_bytes", "size_bytes >= 0");
                table.HasCheckConstraint(
                    "ck_asset_value_content_hash",
                    "content_hash ~ '^[0-9a-f]{64}$'"
                );
                table.HasCheckConstraint(
                    "ck_asset_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_asset");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.StorageKey)
            .HasColumnName("storage_key")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.MimeType).HasColumnName("mime_type").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.SizeBytes)
            .HasColumnName("size_bytes")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.ContentHash)
            .HasColumnName("content_hash")
            .HasColumnOrder(6)
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired();
        builder
            .Property(x => x.RecipeId)
            .HasColumnName("recipe_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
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
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_asset_owner")
            .IsUnique()
            .HasDatabaseName("uq_asset_owner");
        builder
            .HasIndex(x => x.StorageKey, "uq_asset_storage")
            .IsUnique()
            .HasDatabaseName("uq_asset_storage");
        builder
            .HasIndex(new[] { "UserId", "RecipeId" }, "ix_asset_ref_user_id_recipe_id")
            .HasDatabaseName("ix_asset_ref_user_id_recipe_id");
        builder
            .HasIndex(new[] { "UserId", "BrewSessionId" }, "ix_asset_ref_user_id_brew_session_id")
            .HasDatabaseName("ix_asset_ref_user_id_brew_session_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.AssetItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_asset_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeRow>(x => x.Recipe)
            .WithMany(x => x.AssetItems)
            .HasForeignKey("UserId", "RecipeId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_asset_user_id_recipe_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.AssetItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_asset_user_id_brew_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
