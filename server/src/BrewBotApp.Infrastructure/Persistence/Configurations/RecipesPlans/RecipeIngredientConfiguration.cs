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

public sealed class RecipeIngredientRowConfiguration : IEntityTypeConfiguration<RecipeIngredientRow>
{
    public void Configure(EntityTypeBuilder<RecipeIngredientRow> builder)
    {
        builder.ToTable(
            "recipe_ingredient",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_amount",
                    "amount <> 'NaN'::numeric AND amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_unit",
                    "unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_recipe_ingredient_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_crop_year",
                    "crop_year >= 1900"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint("ck_recipe_ingredient_value_position", "position >= 0");
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_value_stage",
                    "stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')"
                );
                table.HasCheckConstraint("ck_recipe_ingredient_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_count",
                    "unit <> 'each' OR amount = trunc(amount)"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_recipe_ingredient_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
                table.HasCheckConstraint("ck_recipe_ingredient_positive_quantity", "amount > 0");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_recipe_ingredient");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.RecipeVersionId)
            .HasColumnName("recipe_version_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.Unit)
            .HasColumnName("unit")
            .HasColumnOrder(6)
            .HasMaxLength(40)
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
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(21).IsRequired();
        builder
            .Property(x => x.Stage)
            .HasColumnName("stage")
            .HasColumnOrder(22)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(23).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(24)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_recipe_ingredient_owner")
            .IsUnique()
            .HasDatabaseName("uq_recipe_ingredient_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.RecipeVersionId,
                x.Id,
            })
            .HasName("uq_recipe_ingredient_anchor_user_id_recipe_version_id_id");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_recipe_ingredient_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_recipe_ingredient_ref_canonical_ingredient_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.RecipeIngredientItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_ingredient_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.RecipeIngredientItems)
            .HasForeignKey("UserId", "RecipeVersionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_recipe_ingredient_user_id_recipe_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.RecipeIngredientItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_ingredient_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
