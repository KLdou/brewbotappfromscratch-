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

public sealed class MeasurementRevisionRowConfiguration
    : IEntityTypeConfiguration<MeasurementRevisionRow>
{
    public void Configure(EntityTypeBuilder<MeasurementRevisionRow> builder)
    {
        builder.ToTable(
            "measurement_revision",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_revision_number",
                    "revision_number >= 1"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_raw_value",
                    "raw_value <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_raw_unit",
                    "btrim(raw_unit) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_stage",
                    "stage IN ('Mash', 'PreBoil', 'Boil', 'PostBoil', 'IntoFermenter', 'Fermentation', 'Packaging', 'Other', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_method",
                    "method IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Volumetric', 'Other', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_device_name_snapshot",
                    "btrim(device_name_snapshot) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_temperature_c",
                    "temperature_c <> 'NaN'::numeric AND temperature_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_observed_time_zone",
                    "btrim(observed_time_zone) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_time_precision",
                    "time_precision IN ('Date', 'Instant')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_fermentation_context",
                    "fermentation_context IN ('BeforeAlcohol', 'AlcoholPresent', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_instrument_offset",
                    "instrument_offset <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_instrument_offset_unit",
                    "btrim(instrument_offset_unit) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_calibration_temperature_c",
                    "calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_wort_correction_factor",
                    "wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_value_notes",
                    "btrim(notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_revision_precision",
                    "(time_precision = 'Instant') = (observed_at IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_measurement_revision");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.MeasurementId)
            .HasColumnName("measurement_id")
            .HasColumnOrder(2)
            .IsRequired();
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
            .Property(x => x.RawValue)
            .HasColumnName("raw_value")
            .HasColumnOrder(6)
            .HasPrecision(28, 12)
            .IsRequired();
        builder.Property(x => x.RawUnit).HasColumnName("raw_unit").HasColumnOrder(7).IsRequired();
        builder
            .Property(x => x.Stage)
            .HasColumnName("stage")
            .HasColumnOrder(8)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Unknown'");
        builder
            .Property(x => x.StepId)
            .HasColumnName("step_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.Method)
            .HasColumnName("method")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.DeviceId)
            .HasColumnName("device_id")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.DeviceNameSnapshot)
            .HasColumnName("device_name_snapshot")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .Property(x => x.TemperatureC)
            .HasColumnName("temperature_c")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ObservedOn)
            .HasColumnName("observed_on")
            .HasColumnOrder(14)
            .IsRequired();
        builder
            .Property(x => x.ObservedAt)
            .HasColumnName("observed_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ObservedTimeZone)
            .HasColumnName("observed_time_zone")
            .HasColumnOrder(16)
            .IsRequired();
        builder
            .Property(x => x.TimePrecision)
            .HasColumnName("time_precision")
            .HasColumnOrder(17)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.FermentationContext)
            .HasColumnName("fermentation_context")
            .HasColumnOrder(18)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.InstrumentOffset)
            .HasColumnName("instrument_offset")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.InstrumentOffsetUnit)
            .HasColumnName("instrument_offset_unit")
            .HasColumnOrder(20)
            .IsRequired(false);
        builder
            .Property(x => x.CalibrationTemperatureC)
            .HasColumnName("calibration_temperature_c")
            .HasColumnOrder(21)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WortCorrectionFactor)
            .HasColumnName("wort_correction_factor")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.IsVoid)
            .HasColumnName("is_void")
            .HasColumnOrder(23)
            .IsRequired()
            .HasDefaultValueSql("false");
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(24).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(25)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_measurement_revision_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.MeasurementId,
                    x.RevisionNumber,
                },
                "uq_measurement_revision_revision"
            )
            .IsUnique()
            .HasDatabaseName("uq_measurement_revision_revision");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.MeasurementId,
                x.Id,
            })
            .HasName("uq_measurement_revision_anchor_user_id_measurement_id_id");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_measurement_revision_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "ObservedOn", "CreatedAt", "Id" },
                "ix_measurement_revision_density_date"
            )
            .HasDatabaseName("ix_measurement_revision_density_date");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_measurement_revision_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_measurement_revision_ref_user_id_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "DeviceId" },
                "ix_measurement_revision_ref_user_id_device_id"
            )
            .HasDatabaseName("ix_measurement_revision_ref_user_id_device_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "MeasurementId" },
                "ix_measurement_revision_ref_user_id_brew_session_i_81879a9ebe26"
            )
            .HasDatabaseName("ix_measurement_revision_ref_user_id_brew_session_i_81879a9ebe26");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "StepId" },
                "ix_measurement_revision_ref_user_id_brew_session_id_step_id"
            )
            .HasDatabaseName("ix_measurement_revision_ref_user_id_brew_session_id_step_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.MeasurementRevisionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_measurement_revision_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.MeasurementRevisionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_measurement_revision_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementDeviceRow>(x => x.MeasurementDevice)
            .WithMany(x => x.MeasurementRevisionItems)
            .HasForeignKey("UserId", "DeviceId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_measurement_revision_user_id_device_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewMeasurementRow>(x => x.BrewMeasurement)
            .WithMany(x => x.MeasurementRevisionItems)
            .HasForeignKey("UserId", "BrewSessionId", "MeasurementId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_measurement_revision_user_id_brew_session_id_measurement_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStep)
            .WithMany(x => x.MeasurementRevisionItems)
            .HasForeignKey("UserId", "BrewSessionId", "StepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_measurement_revision_user_id_brew_session_id_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
