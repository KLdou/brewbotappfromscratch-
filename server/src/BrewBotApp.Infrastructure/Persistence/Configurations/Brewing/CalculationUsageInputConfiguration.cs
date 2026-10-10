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

public sealed class CalculationUsageInputRowConfiguration
    : IEntityTypeConfiguration<CalculationUsageInputRow>
{
    public void Configure(EntityTypeBuilder<CalculationUsageInputRow> builder)
    {
        builder.ToTable(
            "calculation_usage_input",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_extract_59d998cf1e76",
                    "effective_extract_as_is_percent <> 'NaN'::numeric AND effective_extract_as_is_percent >= 0 AND effective_extract_as_is_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_extract_02fd3e620289",
                    "effective_extract_as_is_percent_source IN ('Snapshot', 'Reference', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_effective_extract_as_is_521792a8175d",
                    "(effective_extract_as_is_percent_source = 'Unknown') = (effective_extract_as_is_percent IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_alpha_acid_percent",
                    "effective_alpha_acid_percent <> 'NaN'::numeric AND effective_alpha_acid_percent >= 0 AND effective_alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_alpha_a_f2d89e78ccf4",
                    "effective_alpha_acid_percent_source IN ('Snapshot', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_effective_alpha_acid_percent_known",
                    "(effective_alpha_acid_percent_source = 'Unknown') = (effective_alpha_acid_percent IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_color_ebc",
                    "effective_color_ebc <> 'NaN'::numeric AND effective_color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_value_effective_color_ebc_source",
                    "effective_color_ebc_source IN ('Snapshot', 'Reference', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_calculation_usage_input_effective_color_ebc_known",
                    "(effective_color_ebc_source = 'Unknown') = (effective_color_ebc IS NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_calculation_usage_input");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CalculationId)
            .HasColumnName("calculation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.UsageRevisionId)
            .HasColumnName("usage_revision_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.CanonicalAtCalculationId)
            .HasColumnName("canonical_at_calculation_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.IngredientReferenceId)
            .HasColumnName("ingredient_reference_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveExtractAsIsPercent)
            .HasColumnName("effective_extract_as_is_percent")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveExtractAsIsPercentSource)
            .HasColumnName("effective_extract_as_is_percent_source")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.EffectiveAlphaAcidPercent)
            .HasColumnName("effective_alpha_acid_percent")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveAlphaAcidPercentSource)
            .HasColumnName("effective_alpha_acid_percent_source")
            .HasColumnOrder(11)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.EffectiveColorEbc)
            .HasColumnName("effective_color_ebc")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveColorEbcSource)
            .HasColumnName("effective_color_ebc_source")
            .HasColumnOrder(13)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_calculation_usage_input_owner")
            .IsUnique()
            .HasDatabaseName("uq_calculation_usage_input_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.CalculationId,
                    x.UsageRevisionId,
                },
                "uq_calculation_usage_input_input"
            )
            .IsUnique()
            .HasDatabaseName("uq_calculation_usage_input_input");
        builder
            .HasIndex(
                new[] { "CanonicalAtCalculationId" },
                "ix_calculation_usage_input_ref_canonical_at_calculation_id"
            )
            .HasDatabaseName("ix_calculation_usage_input_ref_canonical_at_calculation_id");
        builder
            .HasIndex(
                new[] { "IngredientReferenceId" },
                "ix_calculation_usage_input_ref_ingredient_reference_id"
            )
            .HasDatabaseName("ix_calculation_usage_input_ref_ingredient_reference_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "CalculationId" },
                "ix_calculation_usage_input_ref_user_id_brew_sessio_97638b14ef29"
            )
            .HasDatabaseName("ix_calculation_usage_input_ref_user_id_brew_sessio_97638b14ef29");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "UsageRevisionId" },
                "ix_calculation_usage_input_ref_user_id_brew_sessio_924a97dc7a55"
            )
            .HasDatabaseName("ix_calculation_usage_input_ref_user_id_brew_sessio_924a97dc7a55");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.CalculationUsageInputItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_calculation_usage_input_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.CalculationUsageInputItems)
            .HasForeignKey("CanonicalAtCalculationId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_calculation_usage_input_canonical_at_calculation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<IngredientReferenceRow>(x => x.IngredientReference)
            .WithMany(x => x.CalculationUsageInputItems)
            .HasForeignKey("IngredientReferenceId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_calculation_usage_input_ingredient_reference_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewCalculationRow>(x => x.BrewCalculation)
            .WithMany(x => x.CalculationUsageInputItems)
            .HasForeignKey("UserId", "CalculationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewUsageRevisionRow>(x => x.BrewUsageRevision)
            .WithMany(x => x.CalculationUsageInputItems)
            .HasForeignKey("UserId", "BrewSessionId", "UsageRevisionId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_calculation_usage_input_user_id_brew_session_id_739b151de47c")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
