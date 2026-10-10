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

public sealed class UserIdentityRowConfiguration : IEntityTypeConfiguration<UserIdentityRow>
{
    public void Configure(EntityTypeBuilder<UserIdentityRow> builder)
    {
        builder.ToTable(
            "user_identity",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_user_identity_value_provider",
                    "provider IN ('Telegram')"
                );
                table.HasCheckConstraint(
                    "ck_user_identity_value_external_user_id",
                    "btrim(external_user_id) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_user_identity_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_user_identity");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.Provider)
            .HasColumnName("provider")
            .HasColumnOrder(2)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ExternalUserId)
            .HasColumnName("external_user_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.TelegramChatId)
            .HasColumnName("telegram_chat_id")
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
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_user_identity_owner");
        builder
            .HasIndex(
                x => new { x.Provider, x.ExternalUserId },
                "uq_user_identity_provider_external"
            )
            .IsUnique()
            .HasDatabaseName("uq_user_identity_provider_external");
        builder
            .HasIndex(x => x.UserId, "uq_user_identity_one_per_user")
            .IsUnique()
            .HasDatabaseName("uq_user_identity_one_per_user");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithOne(x => x.UserIdentityItem)
            .HasForeignKey<UserIdentityRow>("UserId")
            .HasPrincipalKey<AppUserRow>("Id")
            .HasConstraintName("fk_user_identity_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
