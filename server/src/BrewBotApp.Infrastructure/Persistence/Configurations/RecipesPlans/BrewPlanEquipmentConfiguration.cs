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

public sealed class BrewPlanEquipmentRowConfiguration
    : IEntityTypeConfiguration<BrewPlanEquipmentRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanEquipmentRow> builder)
    {
        builder.ToTable(
            "brew_plan_equipment",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_brew_plan_equipment_value_role", "btrim(role) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_name_snapshot",
                    "btrim(name_snapshot) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_capacity_ml",
                    "capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_working_min_ml",
                    "working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_working_max_ml",
                    "working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_fermentation_max_ml",
                    "fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0"
                );
                table.HasCheckConstraint("ck_brew_plan_equipment_value_watts", "watts >= 1");
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_heating_c_per_second",
                    "heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_value_boil_off_ml_per_hour",
                    "boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_equipment_working_min_ml_range",
                    "working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_equipment");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.EquipmentId)
            .HasColumnName("equipment_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.PowerId)
            .HasColumnName("power_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder.Property(x => x.Role).HasColumnName("role").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.NameSnapshot)
            .HasColumnName("name_snapshot")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.CapacityMl)
            .HasColumnName("capacity_ml")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.WorkingMinMl)
            .HasColumnName("working_min_ml")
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
        builder.Property(x => x.Watts).HasColumnName("watts").HasColumnOrder(11).IsRequired(false);
        builder
            .Property(x => x.HeatingCPerSecond)
            .HasColumnName("heating_c_per_second")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.BoilOffMlPerHour)
            .HasColumnName("boil_off_ml_per_hour")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(15)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_equipment_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_equipment_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewPlanId,
                    x.PlanRevisionId,
                    x.Role,
                    x.EquipmentId,
                },
                "uq_brew_plan_equipment_role_equipment"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_equipment_role_equipment");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_plan_equipment_anchor_user_id_brew_plan_id_99612d0957af");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId" },
                "ix_brew_plan_equipment_ref_user_id_equipment_id"
            )
            .HasDatabaseName("ix_brew_plan_equipment_ref_user_id_equipment_id");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId", "PowerId" },
                "ix_brew_plan_equipment_ref_user_id_equipment_id_power_id"
            )
            .HasDatabaseName("ix_brew_plan_equipment_ref_user_id_equipment_id_power_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanEquipmentItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_equipment_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.BrewPlanEquipmentItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_equipment_user_id_brew_plan_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentRow>(x => x.Equipment)
            .WithMany(x => x.BrewPlanEquipmentItems)
            .HasForeignKey("UserId", "EquipmentId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_equipment_user_id_equipment_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewPlanEquipmentItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_plan_equipment_user_id_brew_plan_id_plan_revision_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentPowerRow>(x => x.EquipmentPower)
            .WithMany(x => x.BrewPlanEquipmentItems)
            .HasForeignKey("UserId", "EquipmentId", "PowerId")
            .HasPrincipalKey("UserId", "EquipmentId", "Id")
            .HasConstraintName("fk_brew_plan_equipment_user_id_equipment_id_power_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
