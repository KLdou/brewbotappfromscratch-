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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Inventory;

public sealed class InventoryItemRowConfiguration : IEntityTypeConfiguration<InventoryItemRow>
{
    public void Configure(EntityTypeBuilder<InventoryItemRow> builder)
    {
        builder.ToTable(
            "inventory_item",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_item_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_initial_amount",
                    "initial_amount <> 'NaN'::numeric AND initial_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_initial_unit",
                    "initial_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_current_amount",
                    "current_amount <> 'NaN'::numeric AND current_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_inventory_item_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint("ck_inventory_item_value_crop_year", "crop_year >= 1900");
                table.HasCheckConstraint(
                    "ck_inventory_item_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_package_state",
                    "package_state IN ('Sealed', 'Open', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_value_storage_location",
                    "btrim(storage_location) <> ''"
                );
                table.HasCheckConstraint("ck_inventory_item_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_inventory_item_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_initial_count",
                    "initial_unit <> 'each' OR initial_amount = trunc(initial_amount)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_current_count",
                    "initial_unit <> 'each' OR current_amount = trunc(current_amount)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_initial_positive",
                    "initial_amount > 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_item_open_date",
                    "opened_on IS NULL OR package_state = 'Open'"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_inventory_item");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(2)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.InitialAmount)
            .HasColumnName("initial_amount")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.InitialUnit)
            .HasColumnName("initial_unit")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CurrentAmount)
            .HasColumnName("current_amount")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.IngredientKind)
            .HasColumnName("ingredient_kind")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.ManufacturerName)
            .HasColumnName("manufacturer_name")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.CountryOfOrigin)
            .HasColumnName("country_of_origin")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder.Property(x => x.Form).HasColumnName("form").HasColumnOrder(10).IsRequired(false);
        builder
            .Property(x => x.CropYear)
            .HasColumnName("crop_year")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.AlphaAcidPercent)
            .HasColumnName("alpha_acid_percent")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbc)
            .HasColumnName("color_ebc")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractPercent)
            .HasColumnName("extract_percent")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractBasis)
            .HasColumnName("extract_basis")
            .HasColumnOrder(15)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.MoisturePercent)
            .HasColumnName("moisture_percent")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationPercent)
            .HasColumnName("concentration_percent")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationBasis)
            .HasColumnName("concentration_basis")
            .HasColumnOrder(18)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.DensityGPerMl)
            .HasColumnName("density_g_per_ml")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.GrainState)
            .HasColumnName("grain_state")
            .HasColumnOrder(20)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.PackageState)
            .HasColumnName("package_state")
            .HasColumnOrder(21)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Unknown'");
        builder
            .Property(x => x.PurchasedOn)
            .HasColumnName("purchased_on")
            .HasColumnOrder(22)
            .IsRequired(false);
        builder
            .Property(x => x.OpenedOn)
            .HasColumnName("opened_on")
            .HasColumnOrder(23)
            .IsRequired(false);
        builder
            .Property(x => x.BestBefore)
            .HasColumnName("best_before")
            .HasColumnOrder(24)
            .IsRequired(false);
        builder
            .Property(x => x.MilledOn)
            .HasColumnName("milled_on")
            .HasColumnOrder(25)
            .IsRequired(false);
        builder
            .Property(x => x.StorageLocation)
            .HasColumnName("storage_location")
            .HasColumnOrder(26)
            .IsRequired(false);
        builder
            .Property(x => x.ShoppingListItemId)
            .HasColumnName("shopping_list_item_id")
            .HasColumnOrder(27)
            .IsRequired(false);
        builder
            .Property(x => x.CurrentValuationId)
            .HasColumnName("current_valuation_id")
            .HasColumnOrder(28)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(29).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(30)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(31)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(32)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(33)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_inventory_item_owner");
        builder
            .HasIndex(
                new[] { "UserId", "CanonicalIngredientId", "InitialUnit", "Id" },
                "ix_inventory_item_active_canonical"
            )
            .HasDatabaseName("ix_inventory_item_active_canonical")
            .HasFilter("archived_at IS NULL");
        builder
            .HasIndex(
                new[] { "UserId", "CanonicalIngredientId", "BestBefore", "OpenedOn", "Id" },
                "ix_inventory_item_open_choice"
            )
            .HasDatabaseName("ix_inventory_item_open_choice")
            .HasFilter("archived_at IS NULL AND package_state = 'Open' AND current_amount > 0");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_inventory_item_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_inventory_item_ref_canonical_ingredient_id");
        builder
            .HasIndex(
                new[] { "UserId", "ShoppingListItemId" },
                "ix_inventory_item_ref_user_id_shopping_list_item_id"
            )
            .HasDatabaseName("ix_inventory_item_ref_user_id_shopping_list_item_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryItemItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_item_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.InventoryItemItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_item_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ShoppingListItemRow>(x => x.ShoppingListItem)
            .WithMany(x => x.InventoryItemItems)
            .HasForeignKey("UserId", "ShoppingListItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_item_user_id_shopping_list_item_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryValuationRow>(x => x.InventoryValuation)
            .WithMany(x => x.InventoryItemItems)
            .HasForeignKey("UserId", "Id", "CurrentValuationId")
            .HasPrincipalKey("UserId", "InventoryItemId", "Id")
            .HasConstraintName("fk_inventory_item_user_id_id_current_valuation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
