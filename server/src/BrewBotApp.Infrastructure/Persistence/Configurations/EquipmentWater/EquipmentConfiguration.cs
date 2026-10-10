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

public sealed class EquipmentRowConfiguration : IEntityTypeConfiguration<EquipmentRow>
{
    public void Configure(EntityTypeBuilder<EquipmentRow> builder)
    {
        builder.ToTable(
            "equipment",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_equipment_value_kind",
                    "kind IN ('Kettle', 'Fermenter', 'Mill', 'Chiller', 'TemperatureController', 'MeasuringDevice', 'Other')"
                );
                table.HasCheckConstraint("ck_equipment_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_equipment_value_operational_status",
                    "operational_status IN ('Unknown', 'Serviceable', 'Faulty', 'Maintenance')"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_status_note",
                    "btrim(status_note) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_capacity_ml",
                    "capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_working_min_ml",
                    "working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_working_recommended_ml",
                    "working_recommended_ml <> 'NaN'::numeric AND working_recommended_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_working_max_ml",
                    "working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_fermentation_max_ml",
                    "fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_value_boil_off_ml_per_hour",
                    "boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0"
                );
                table.HasCheckConstraint("ck_equipment_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_equipment_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_equipment_working_min_ml_range",
                    "working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_equipment");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(2)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.OperationalStatus)
            .HasColumnName("operational_status")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Unknown'");
        builder
            .Property(x => x.StatusNote)
            .HasColumnName("status_note")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.CapacityMl)
            .HasColumnName("capacity_ml")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WorkingMinMl)
            .HasColumnName("working_min_ml")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WorkingRecommendedMl)
            .HasColumnName("working_recommended_ml")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WorkingMaxMl)
            .HasColumnName("working_max_ml")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.FermentationMaxMl)
            .HasColumnName("fermentation_max_ml")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.BoilOffMlPerHour)
            .HasColumnName("boil_off_ml_per_hour")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(12).IsRequired(false);
        builder
            .Property(x => x.Metadata)
            .HasColumnName("metadata")
            .HasColumnOrder(13)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(16)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(17)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_equipment_owner");
        builder
            .HasIndex(new[] { "UserId", "UpdatedAt", "Id" }, "ix_equipment_viewer")
            .HasDatabaseName("ix_equipment_viewer")
            .HasFilter("archived_at IS NULL")
            .IsDescending(false, true, false);
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.EquipmentItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_equipment_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
