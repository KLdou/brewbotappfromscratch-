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

public sealed class EquipmentPerformanceRowConfiguration
    : IEntityTypeConfiguration<EquipmentPerformanceRow>
{
    public void Configure(EntityTypeBuilder<EquipmentPerformanceRow> builder)
    {
        builder.ToTable(
            "equipment_performance",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_equipment_performance_value_heating_c_per_second",
                    "heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_performance_value_boil_off_ml_per_hour",
                    "boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0"
                );
                table.HasCheckConstraint(
                    "ck_equipment_performance_value_sample_count",
                    "sample_count >= 1"
                );
                table.HasCheckConstraint(
                    "ck_equipment_performance_value_state",
                    "state IN ('Suggested', 'Accepted', 'Dismissed')"
                );
                table.HasCheckConstraint(
                    "ck_equipment_performance_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_equipment_performance");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.EquipmentId)
            .HasColumnName("equipment_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.PowerId)
            .HasColumnName("power_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.HeatingCPerSecond)
            .HasColumnName("heating_c_per_second")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.BoilOffMlPerHour)
            .HasColumnName("boil_off_ml_per_hour")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SampleCount)
            .HasColumnName("sample_count")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.SampleFrom)
            .HasColumnName("sample_from")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.SampleTo)
            .HasColumnName("sample_to")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.State)
            .HasColumnName("state")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.DecisionOperationId)
            .HasColumnName("decision_operation_id")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(13)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_equipment_performance_owner")
            .IsUnique()
            .HasDatabaseName("uq_equipment_performance_owner");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId" },
                "ix_equipment_performance_ref_user_id_equipment_id"
            )
            .HasDatabaseName("ix_equipment_performance_ref_user_id_equipment_id");
        builder
            .HasIndex(
                new[] { "UserId", "DecisionOperationId" },
                "ix_equipment_performance_ref_user_id_decision_operation_id"
            )
            .HasDatabaseName("ix_equipment_performance_ref_user_id_decision_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId", "PowerId" },
                "ix_equipment_performance_ref_user_id_equipment_id_power_id"
            )
            .HasDatabaseName("ix_equipment_performance_ref_user_id_equipment_id_power_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.EquipmentPerformanceItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_equipment_performance_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentRow>(x => x.Equipment)
            .WithMany(x => x.EquipmentPerformanceItems)
            .HasForeignKey("UserId", "EquipmentId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_equipment_performance_user_id_equipment_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.EquipmentPerformanceItems)
            .HasForeignKey("UserId", "DecisionOperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_equipment_performance_user_id_decision_operation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentPowerRow>(x => x.EquipmentPower)
            .WithMany(x => x.EquipmentPerformanceItems)
            .HasForeignKey("UserId", "EquipmentId", "PowerId")
            .HasPrincipalKey("UserId", "EquipmentId", "Id")
            .HasConstraintName("fk_equipment_performance_user_id_equipment_id_power_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
