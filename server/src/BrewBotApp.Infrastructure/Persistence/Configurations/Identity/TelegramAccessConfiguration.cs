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

public sealed class TelegramAccessRowConfiguration : IEntityTypeConfiguration<TelegramAccessRow>
{
    public void Configure(EntityTypeBuilder<TelegramAccessRow> builder)
    {
        builder.ToTable(
            "telegram_access",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_telegram_access_value_telegram_user_id",
                    "telegram_user_id > 0"
                );
                table.HasCheckConstraint("ck_telegram_access_value_note", "btrim(note) <> ''");
                table.HasCheckConstraint(
                    "ck_telegram_access_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_telegram_access");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.TelegramUserId)
            .HasColumnName("telegram_user_id")
            .HasColumnOrder(1)
            .IsRequired();
        builder
            .Property(x => x.Allowed)
            .HasColumnName("allowed")
            .HasColumnOrder(2)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.ChangedByUserId)
            .HasColumnName("changed_by_user_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder.Property(x => x.Note).HasColumnName("note").HasColumnOrder(4).IsRequired(false);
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
            .HasIndex(x => x.TelegramUserId, "uq_telegram_access_external")
            .IsUnique()
            .HasDatabaseName("uq_telegram_access_external");
        builder
            .HasIndex(new[] { "ChangedByUserId" }, "ix_telegram_access_ref_changed_by_user_id")
            .HasDatabaseName("ix_telegram_access_ref_changed_by_user_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.TelegramAccessItems)
            .HasForeignKey("ChangedByUserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_telegram_access_changed_by_user_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
