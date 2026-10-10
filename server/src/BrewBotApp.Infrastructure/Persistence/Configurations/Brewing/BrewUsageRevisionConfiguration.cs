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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Brewing;

public sealed class BrewUsageRevisionRowConfiguration
    : IEntityTypeConfiguration<BrewUsageRevisionRow>
{
    public void Configure(EntityTypeBuilder<BrewUsageRevisionRow> builder)
    {
        builder.ToTable(
            "brew_usage_revision",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_revision_number",
                    "revision_number >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_amount",
                    "amount <> 'NaN'::numeric AND amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_unit",
                    "unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_brew_usage_revision_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_crop_year",
                    "crop_year >= 1900"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_value_notes",
                    "btrim(notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_amount_void",
                    "(is_void AND amount = 0) OR (NOT is_void AND amount > 0)"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_count",
                    "unit <> 'each' OR amount = trunc(amount)"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_brew_usage_revision_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_usage_revision");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.UsageId).HasColumnName("usage_id").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.RevisionNumber)
            .HasColumnName("revision_number")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.CanonicalAtUseId)
            .HasColumnName("canonical_at_use_id")
            .HasColumnOrder(7)
            .IsRequired(false);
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
            .Property(x => x.ValuationId)
            .HasColumnName("valuation_id")
            .HasColumnOrder(24)
            .IsRequired(false);
        builder
            .Property(x => x.OccurredAt)
            .HasColumnName("occurred_at")
            .HasColumnOrder(25)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.IsVoid)
            .HasColumnName("is_void")
            .HasColumnOrder(26)
            .IsRequired()
            .HasDefaultValueSql("false");
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(27).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(28)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_brew_usage_revision_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.UsageId,
                    x.RevisionNumber,
                },
                "uq_brew_usage_revision_revision"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_usage_revision_revision");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.UsageId,
                x.Id,
            })
            .HasName("uq_brew_usage_revision_anchor_user_id_usage_id_id");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_brew_usage_revision_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_brew_usage_revision_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_brew_usage_revision_ref_user_id_operation_id");
        builder
            .HasIndex(
                new[] { "CanonicalAtUseId" },
                "ix_brew_usage_revision_ref_canonical_at_use_id"
            )
            .HasDatabaseName("ix_brew_usage_revision_ref_canonical_at_use_id");
        builder
            .HasIndex(
                new[] { "UserId", "ValuationId" },
                "ix_brew_usage_revision_ref_user_id_valuation_id"
            )
            .HasDatabaseName("ix_brew_usage_revision_ref_user_id_valuation_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "UsageId" },
                "ix_brew_usage_revision_ref_user_id_brew_session_id_usage_id"
            )
            .HasDatabaseName("ix_brew_usage_revision_ref_user_id_brew_session_id_usage_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewUsageRevisionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_usage_revision_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.BrewUsageRevisionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_usage_revision_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.BrewUsageRevisionItems)
            .HasForeignKey("CanonicalAtUseId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_usage_revision_canonical_at_use_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryValuationRow>(x => x.InventoryValuation)
            .WithMany(x => x.BrewUsageRevisionItems)
            .HasForeignKey("UserId", "ValuationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_usage_revision_user_id_valuation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewIngredientUsageRow>(x => x.BrewIngredientUsage)
            .WithMany(x => x.BrewUsageRevisionItems)
            .HasForeignKey("UserId", "BrewSessionId", "UsageId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_usage_revision_user_id_brew_session_id_usage_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
