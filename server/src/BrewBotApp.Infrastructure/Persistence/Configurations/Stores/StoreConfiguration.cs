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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Stores;

public sealed class StoreRowConfiguration : IEntityTypeConfiguration<StoreRow>
{
    public void Configure(EntityTypeBuilder<StoreRow> builder)
    {
        builder.ToTable(
            "store",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_store_value_key", "btrim(key) <> ''");
                table.HasCheckConstraint("ck_store_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint("ck_store_value_base_url", "btrim(base_url) <> ''");
                table.HasCheckConstraint(
                    "ck_store_value_default_currency",
                    "default_currency ~ '^[A-Z]{3}$'"
                );
                table.HasCheckConstraint("ck_store_value_region", "btrim(region) <> ''");
                table.HasCheckConstraint(
                    "ck_store_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_store");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.Key).HasColumnName("key").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).IsRequired();
        builder.Property(x => x.BaseUrl).HasColumnName("base_url").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.DefaultCurrency)
            .HasColumnName("default_currency")
            .HasColumnOrder(4)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired();
        builder.Property(x => x.Region).HasColumnName("region").HasColumnOrder(5).IsRequired(false);
        builder
            .Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnOrder(6)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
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
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasIndex(x => x.Key, "uq_store_key").IsUnique().HasDatabaseName("uq_store_key");
    }
}
