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

public sealed class StoreOfferHistoryRowConfiguration
    : IEntityTypeConfiguration<StoreOfferHistoryRow>
{
    public void Configure(EntityTypeBuilder<StoreOfferHistoryRow> builder)
    {
        builder.ToTable(
            "store_offer_history",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_store_offer_history_value_regular_price",
                    "regular_price <> 'NaN'::numeric AND regular_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_history_value_current_price",
                    "current_price <> 'NaN'::numeric AND current_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_history_value_price_whole",
                    "price_whole <> 'NaN'::numeric AND price_whole >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_history_value_price_milled",
                    "price_milled <> 'NaN'::numeric AND price_milled >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_history_value_currency",
                    "currency ~ '^[A-Z]{3}$'"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_store_offer_history");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.StoreOfferId)
            .HasColumnName("store_offer_id")
            .HasColumnOrder(1)
            .IsRequired();
        builder
            .Property(x => x.ObservedAt)
            .HasColumnName("observed_at")
            .HasColumnOrder(2)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.RegularPrice)
            .HasColumnName("regular_price")
            .HasColumnOrder(3)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.CurrentPrice)
            .HasColumnName("current_price")
            .HasColumnOrder(4)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.PriceWhole)
            .HasColumnName("price_whole")
            .HasColumnOrder(5)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.PriceMilled)
            .HasColumnName("price_milled")
            .HasColumnOrder(6)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.Currency)
            .HasColumnName("currency")
            .HasColumnOrder(7)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired();
        builder.Property(x => x.InStock).HasColumnName("in_stock").HasColumnOrder(8).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(
                new[] { "StoreOfferId", "ObservedAt", "Id" },
                "ix_store_offer_history_history"
            )
            .HasDatabaseName("ix_store_offer_history_history")
            .IsDescending(false, true, false);
        builder
            .HasOne<StoreOfferRow>(x => x.StoreOffer)
            .WithMany(x => x.StoreOfferHistoryItems)
            .HasForeignKey("StoreOfferId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_store_offer_history_store_offer_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
