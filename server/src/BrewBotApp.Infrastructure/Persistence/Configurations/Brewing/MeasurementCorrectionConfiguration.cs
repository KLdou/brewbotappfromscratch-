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

public sealed class MeasurementCorrectionRowConfiguration
    : IEntityTypeConfiguration<MeasurementCorrectionRow>
{
    public void Configure(EntityTypeBuilder<MeasurementCorrectionRow> builder)
    {
        builder.ToTable(
            "measurement_correction",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_formula_key",
                    "btrim(formula_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_formula_version",
                    "btrim(formula_version) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_corrected_value",
                    "corrected_value <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_corrected_unit",
                    "btrim(corrected_unit) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_original_extract_brix",
                    "original_extract_brix <> 'NaN'::numeric AND original_extract_brix >= 0 AND original_extract_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_state",
                    "state IN ('Calculated', 'Unavailable')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_value_unavailable_reason",
                    "btrim(unavailable_reason) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_correction_result",
                    "(state = 'Calculated' AND corrected_value IS NOT NULL AND corrected_unit IS NOT NULL AND unavailable_reason IS NULL) OR (state = 'Unavailable' AND corrected_value IS NULL AND corrected_unit IS NULL AND unavailable_reason IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_measurement_correction");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.MeasurementRevisionId)
            .HasColumnName("measurement_revision_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.OriginalExtractRevisionId)
            .HasColumnName("original_extract_revision_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.FormulaKey)
            .HasColumnName("formula_key")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.FormulaVersion)
            .HasColumnName("formula_version")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.CorrectedValue)
            .HasColumnName("corrected_value")
            .HasColumnOrder(7)
            .HasPrecision(28, 12)
            .IsRequired(false);
        builder
            .Property(x => x.CorrectedUnit)
            .HasColumnName("corrected_unit")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalExtractBrix)
            .HasColumnName("original_extract_brix")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.State)
            .HasColumnName("state")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.UnavailableReason)
            .HasColumnName("unavailable_reason")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_measurement_correction_owner")
            .IsUnique()
            .HasDatabaseName("uq_measurement_correction_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.MeasurementRevisionId,
                x.Id,
            })
            .HasName("uq_measurement_correction_anchor_user_id_measureme_e1d9f97a357c");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "MeasurementRevisionId" },
                "ix_measurement_correction_ref_user_id_brew_session_52c4da34fb6c"
            )
            .HasDatabaseName("ix_measurement_correction_ref_user_id_brew_session_52c4da34fb6c");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "OriginalExtractRevisionId" },
                "ix_measurement_correction_ref_user_id_brew_session_5f0329e38105"
            )
            .HasDatabaseName("ix_measurement_correction_ref_user_id_brew_session_5f0329e38105");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.MeasurementCorrectionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_measurement_correction_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementRevisionRow>(x =>
                x.MeasurementRevisionByUserIdBrewSessionIdMeasurementRevisionId
            )
            .WithMany(x => x.MeasurementCorrectionByUserIdBrewSessionIdMeasurementRevisionIdItems)
            .HasForeignKey("UserId", "BrewSessionId", "MeasurementRevisionId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_measurement_correction_user_id_brew_session_id__ba69d5f087ab")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementRevisionRow>(x =>
                x.MeasurementRevisionByUserIdBrewSessionIdOriginalExtractRevisionId
            )
            .WithMany(x =>
                x.MeasurementCorrectionByUserIdBrewSessionIdOriginalExtractRevisionIdItems
            )
            .HasForeignKey("UserId", "BrewSessionId", "OriginalExtractRevisionId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_measurement_correction_user_id_brew_session_id__4fcdf2bf3286")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
