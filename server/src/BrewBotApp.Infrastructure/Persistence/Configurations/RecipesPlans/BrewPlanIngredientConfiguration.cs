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

public sealed class BrewPlanIngredientRowConfiguration
    : IEntityTypeConfiguration<BrewPlanIngredientRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanIngredientRow> builder)
    {
        builder.ToTable(
            "brew_plan_ingredient",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_amount",
                    "amount <> 'NaN'::numeric AND amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_unit",
                    "unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_brew_plan_ingredient_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_crop_year",
                    "crop_year >= 1900"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_property_basis",
                    "property_basis IN ('Package', 'Recipe', 'Reference', 'Explicit', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_stock_mode",
                    "stock_mode IN ('Tracked', 'AssumedAvailable')"
                );
                table.HasCheckConstraint("ck_brew_plan_ingredient_value_position", "position >= 0");
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_value_stage",
                    "stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_unmapped_tracked",
                    "canonical_ingredient_id IS NOT NULL OR stock_mode = 'AssumedAvailable' OR unmapped_package_id IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_count",
                    "unit <> 'each' OR amount = trunc(amount)"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_ingredient_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
                table.HasCheckConstraint("ck_brew_plan_ingredient_positive_quantity", "amount > 0");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_ingredient");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.SourceRecipeVersionId)
            .HasColumnName("source_recipe_version_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.SourceIngredientId)
            .HasColumnName("source_ingredient_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.UnmappedPackageId)
            .HasColumnName("unmapped_package_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(7)
            .IsRequired();
        builder
            .Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.Unit)
            .HasColumnName("unit")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.IngredientKind)
            .HasColumnName("ingredient_kind")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.ManufacturerName)
            .HasColumnName("manufacturer_name")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.CountryOfOrigin)
            .HasColumnName("country_of_origin")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder.Property(x => x.Form).HasColumnName("form").HasColumnOrder(13).IsRequired(false);
        builder
            .Property(x => x.CropYear)
            .HasColumnName("crop_year")
            .HasColumnOrder(14)
            .IsRequired(false);
        builder
            .Property(x => x.AlphaAcidPercent)
            .HasColumnName("alpha_acid_percent")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbc)
            .HasColumnName("color_ebc")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractPercent)
            .HasColumnName("extract_percent")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractBasis)
            .HasColumnName("extract_basis")
            .HasColumnOrder(18)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.MoisturePercent)
            .HasColumnName("moisture_percent")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationPercent)
            .HasColumnName("concentration_percent")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationBasis)
            .HasColumnName("concentration_basis")
            .HasColumnOrder(21)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.DensityGPerMl)
            .HasColumnName("density_g_per_ml")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.GrainState)
            .HasColumnName("grain_state")
            .HasColumnOrder(23)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.IngredientReferenceId)
            .HasColumnName("ingredient_reference_id")
            .HasColumnOrder(24)
            .IsRequired(false);
        builder
            .Property(x => x.PropertyBasis)
            .HasColumnName("property_basis")
            .HasColumnOrder(25)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.StockMode)
            .HasColumnName("stock_mode")
            .HasColumnOrder(26)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(27).IsRequired();
        builder
            .Property(x => x.Stage)
            .HasColumnName("stage")
            .HasColumnOrder(28)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(29)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(30)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_ingredient_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_ingredient_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_plan_ingredient_anchor_user_id_brew_plan_i_9392b48e377a");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_brew_plan_ingredient_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_brew_plan_ingredient_ref_canonical_ingredient_id");
        builder
            .HasIndex(
                new[] { "UserId", "UnmappedPackageId" },
                "ix_brew_plan_ingredient_ref_user_id_unmapped_package_id"
            )
            .HasDatabaseName("ix_brew_plan_ingredient_ref_user_id_unmapped_package_id");
        builder
            .HasIndex(
                new[] { "IngredientReferenceId" },
                "ix_brew_plan_ingredient_ref_ingredient_reference_id"
            )
            .HasDatabaseName("ix_brew_plan_ingredient_ref_ingredient_reference_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "SourceRecipeVersionId" },
                "ix_brew_plan_ingredient_ref_user_id_brew_plan_id_p_dd320b58fae7"
            )
            .HasDatabaseName("ix_brew_plan_ingredient_ref_user_id_brew_plan_id_p_dd320b58fae7");
        builder
            .HasIndex(
                new[] { "UserId", "SourceRecipeVersionId", "SourceIngredientId" },
                "ix_brew_plan_ingredient_ref_user_id_source_recipe__1c5545834d19"
            )
            .HasDatabaseName("ix_brew_plan_ingredient_ref_user_id_source_recipe__1c5545834d19");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_ingredient_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_ingredient_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("UserId", "UnmappedPackageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_ingredient_user_id_unmapped_package_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<IngredientReferenceRow>(x => x.IngredientReference)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("IngredientReferenceId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_ingredient_ingredient_reference_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "SourceRecipeVersionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id", "SourceRecipeVersionId")
            .HasConstraintName("fk_brew_plan_ingredient_user_id_brew_plan_id_plan__376f8636a9a1")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeIngredientRow>(x => x.RecipeIngredient)
            .WithMany(x => x.BrewPlanIngredientItems)
            .HasForeignKey("UserId", "SourceRecipeVersionId", "SourceIngredientId")
            .HasPrincipalKey("UserId", "RecipeVersionId", "Id")
            .HasConstraintName("fk_brew_plan_ingredient_user_id_source_recipe_vers_4cd3a171460f")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
