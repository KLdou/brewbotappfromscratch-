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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Identity;

public sealed class ApiSessionRowConfiguration : IEntityTypeConfiguration<ApiSessionRow>
{
    public void Configure(EntityTypeBuilder<ApiSessionRow> builder)
    {
        builder.ToTable(
            "api_session",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_api_session_value_token_digest",
                    "octet_length(token_digest) = 32"
                );
                table.HasCheckConstraint(
                    "ck_api_session_value_permission",
                    "permission IN ('Viewer')"
                );
                table.HasCheckConstraint(
                    "ck_api_session_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint("ck_api_session_expires", "expires_at > created_at");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_api_session");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.TokenDigest)
            .HasColumnName("token_digest")
            .HasColumnOrder(2)
            .HasColumnType("bytea")
            .IsRequired();
        builder
            .Property(x => x.Permission)
            .HasColumnName("permission")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Viewer'");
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
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(8)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_api_session_owner")
            .IsUnique()
            .HasDatabaseName("uq_api_session_owner");
        builder
            .HasIndex(x => x.TokenDigest, "uq_api_session_token")
            .IsUnique()
            .HasDatabaseName("uq_api_session_token");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ApiSessionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_api_session_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
