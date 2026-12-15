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

public sealed class CalculationMeasurementInputRowConfiguration
    : IEntityTypeConfiguration<CalculationMeasurementInputRow>
{
    public void Configure(EntityTypeBuilder<CalculationMeasurementInputRow> builder)
    {
        builder.ToTable(
            "calculation_measurement_input",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_calculation_measurement_input_value_role",
                    "role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_calculation_measurement_input");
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
            .Property(x => x.MeasurementRevisionId)
            .HasColumnName("measurement_revision_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.CorrectionId)
            .HasColumnName("correction_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.Role)
            .HasColumnName("role")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_calculation_measurement_input_owner")
            .IsUnique()
            .HasDatabaseName("uq_calculation_measurement_input_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.CalculationId,
                    x.MeasurementRevisionId,
                },
                "uq_calculation_measurement_input_input"
            )
            .IsUnique()
            .HasDatabaseName("uq_calculation_measurement_input_input");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.CalculationId,
                    x.Role,
                },
                "uq_calculation_measurement_input_role"
            )
            .IsUnique()
            .HasDatabaseName("uq_calculation_measurement_input_role");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "CalculationId" },
                "ix_calculation_measurement_input_ref_user_id_brew__299b30495c27"
            )
            .HasDatabaseName("ix_calculation_measurement_input_ref_user_id_brew__299b30495c27");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "MeasurementRevisionId" },
                "ix_calculation_measurement_input_ref_user_id_brew__9266b6b99589"
            )
            .HasDatabaseName("ix_calculation_measurement_input_ref_user_id_brew__9266b6b99589");
        builder
            .HasIndex(
                new[] { "UserId", "MeasurementRevisionId", "CorrectionId" },
                "ix_calculation_measurement_input_ref_user_id_measu_df7285dbcf3b"
            )
            .HasDatabaseName("ix_calculation_measurement_input_ref_user_id_measu_df7285dbcf3b");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.CalculationMeasurementInputItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_calculation_measurement_input_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewCalculationRow>(x => x.BrewCalculation)
            .WithMany(x => x.CalculationMeasurementInputItems)
            .HasForeignKey("UserId", "CalculationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementRevisionRow>(x => x.MeasurementRevision)
            .WithMany(x => x.CalculationMeasurementInputItems)
            .HasForeignKey("UserId", "BrewSessionId", "MeasurementRevisionId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_calculation_measurement_input_user_id_brew_sess_10d27cc78c7d")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementCorrectionRow>(x => x.MeasurementCorrection)
            .WithMany(x => x.CalculationMeasurementInputItems)
            .HasForeignKey("UserId", "MeasurementRevisionId", "CorrectionId")
            .HasPrincipalKey("UserId", "MeasurementRevisionId", "Id")
            .HasConstraintName("fk_calculation_measurement_input_user_id_measureme_9b917840b1c3")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
