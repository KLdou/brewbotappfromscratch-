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

public sealed class StoreOfferRowConfiguration : IEntityTypeConfiguration<StoreOfferRow>
{
    public void Configure(EntityTypeBuilder<StoreOfferRow> builder)
    {
        builder.ToTable(
            "store_offer",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_store_offer_value_source_key",
                    "btrim(source_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint("ck_store_offer_value_url", "btrim(url) <> ''");
                table.HasCheckConstraint(
                    "ck_store_offer_value_package_amount",
                    "package_amount <> 'NaN'::numeric AND package_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_package_unit",
                    "package_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_store_offer_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint("ck_store_offer_value_crop_year", "crop_year >= 1900");
                table.HasCheckConstraint(
                    "ck_store_offer_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_regular_price",
                    "regular_price <> 'NaN'::numeric AND regular_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_current_price",
                    "current_price <> 'NaN'::numeric AND current_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_price_whole",
                    "price_whole <> 'NaN'::numeric AND price_whole >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_price_milled",
                    "price_milled <> 'NaN'::numeric AND price_milled >= 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_currency",
                    "currency ~ '^[A-Z]{3}$'"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_mapping_status",
                    "mapping_status IN ('Mapped', 'NeedsReview', 'Unmapped')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_mapping",
                    "(mapping_status <> 'Mapped' OR canonical_ingredient_id IS NOT NULL) AND (mapping_status <> 'Unmapped' OR canonical_ingredient_id IS NULL) AND (NOT mapping_confirmed OR mapping_status = 'Mapped')"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_package_count",
                    "package_unit <> 'each' OR package_amount = trunc(package_amount)"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_store_offer_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
                table.HasCheckConstraint("ck_store_offer_positive_quantity", "package_amount > 0");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_store_offer");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.StoreId).HasColumnName("store_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(2)
            .IsRequired(false);
        builder
            .Property(x => x.SourceKey)
            .HasColumnName("source_key")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(4)
            .IsRequired();
        builder.Property(x => x.Url).HasColumnName("url").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.PackageAmount)
            .HasColumnName("package_amount")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.PackageUnit)
            .HasColumnName("package_unit")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.IngredientKind)
            .HasColumnName("ingredient_kind")
            .HasColumnOrder(8)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.ManufacturerName)
            .HasColumnName("manufacturer_name")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.CountryOfOrigin)
            .HasColumnName("country_of_origin")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder.Property(x => x.Form).HasColumnName("form").HasColumnOrder(11).IsRequired(false);
        builder
            .Property(x => x.CropYear)
            .HasColumnName("crop_year")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .Property(x => x.AlphaAcidPercent)
            .HasColumnName("alpha_acid_percent")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbc)
            .HasColumnName("color_ebc")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractPercent)
            .HasColumnName("extract_percent")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractBasis)
            .HasColumnName("extract_basis")
            .HasColumnOrder(16)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.MoisturePercent)
            .HasColumnName("moisture_percent")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationPercent)
            .HasColumnName("concentration_percent")
            .HasColumnOrder(18)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationBasis)
            .HasColumnName("concentration_basis")
            .HasColumnOrder(19)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.DensityGPerMl)
            .HasColumnName("density_g_per_ml")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.GrainState)
            .HasColumnName("grain_state")
            .HasColumnOrder(21)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.RegularPrice)
            .HasColumnName("regular_price")
            .HasColumnOrder(22)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.CurrentPrice)
            .HasColumnName("current_price")
            .HasColumnOrder(23)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.PriceWhole)
            .HasColumnName("price_whole")
            .HasColumnOrder(24)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.PriceMilled)
            .HasColumnName("price_milled")
            .HasColumnOrder(25)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.Currency)
            .HasColumnName("currency")
            .HasColumnOrder(26)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired();
        builder.Property(x => x.InStock).HasColumnName("in_stock").HasColumnOrder(27).IsRequired();
        builder
            .Property(x => x.MappingStatus)
            .HasColumnName("mapping_status")
            .HasColumnOrder(28)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.MappingConfirmed)
            .HasColumnName("mapping_confirmed")
            .HasColumnOrder(29)
            .IsRequired()
            .HasDefaultValueSql("false");
        builder
            .Property(x => x.LastSeenAt)
            .HasColumnName("last_seen_at")
            .HasColumnOrder(30)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.LastSuccessfulUpdateAt)
            .HasColumnName("last_successful_update_at")
            .HasColumnOrder(31)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.MissingSince)
            .HasColumnName("missing_since")
            .HasColumnOrder(32)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(33)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(34)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(35)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(36)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .HasIndex(new[] { "StoreId", "SourceKey" }, "ix_store_offer_source_key")
            .HasDatabaseName("ix_store_offer_source_key")
            .IsUnique()
            .HasFilter("source_key IS NOT NULL");
        builder
            .HasIndex(new[] { "StoreId", "Url" }, "ix_store_offer_active_url")
            .HasDatabaseName("ix_store_offer_active_url")
            .IsUnique()
            .HasFilter("archived_at IS NULL");
        builder
            .HasIndex(
                new[] { "StoreId", "CanonicalIngredientId", "InStock", "Id" },
                "ix_store_offer_recommend"
            )
            .HasDatabaseName("ix_store_offer_recommend")
            .HasFilter("archived_at IS NULL AND mapping_status = 'Mapped'");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_store_offer_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_store_offer_ref_canonical_ingredient_id");
        builder
            .HasOne<StoreRow>(x => x.Store)
            .WithMany(x => x.StoreOfferItems)
            .HasForeignKey("StoreId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_store_offer_store_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.StoreOfferItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_store_offer_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
