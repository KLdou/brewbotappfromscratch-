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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.EquipmentWater;

public sealed class MeasurementDeviceRowConfiguration
    : IEntityTypeConfiguration<MeasurementDeviceRow>
{
    public void Configure(EntityTypeBuilder<MeasurementDeviceRow> builder)
    {
        builder.ToTable(
            "measurement_device",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_measurement_device_value_kind",
                    "kind IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_measurement_device_value_raw_offset",
                    "raw_offset <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_measurement_device_value_offset_unit",
                    "btrim(offset_unit) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_measurement_device_value_calibration_temperature_c",
                    "calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_measurement_device_value_wort_correction_factor",
                    "wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0"
                );
                table.HasCheckConstraint("ck_measurement_device_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_measurement_device_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_measurement_device");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.EquipmentId)
            .HasColumnName("equipment_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.RawOffset)
            .HasColumnName("raw_offset")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.OffsetUnit)
            .HasColumnName("offset_unit")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.CalibrationTemperatureC)
            .HasColumnName("calibration_temperature_c")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WortCorrectionFactor)
            .HasColumnName("wort_correction_factor")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(8).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(11)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_measurement_device_owner");
        builder
            .HasIndex(x => new { x.UserId, x.EquipmentId }, "uq_measurement_device_equipment")
            .IsUnique()
            .HasDatabaseName("uq_measurement_device_equipment");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.MeasurementDeviceItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_measurement_device_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentRow>(x => x.Equipment)
            .WithOne(x => x.MeasurementDeviceItem)
            .HasForeignKey<MeasurementDeviceRow>("UserId", "EquipmentId")
            .HasPrincipalKey<EquipmentRow>("UserId", "Id")
            .HasConstraintName("fk_measurement_device_user_id_equipment_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
