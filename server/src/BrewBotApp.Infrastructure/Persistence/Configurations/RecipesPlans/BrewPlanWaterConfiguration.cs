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

public sealed class BrewPlanWaterRowConfiguration : IEntityTypeConfiguration<BrewPlanWaterRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanWaterRow> builder)
    {
        builder.ToTable(
            "brew_plan_water",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_kind",
                    "kind IN ('Mash', 'Sparge')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_name",
                    "btrim(source_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_volume_ml",
                    "volume_ml <> 'NaN'::numeric AND volume_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_ca_ppm",
                    "source_ca_ppm <> 'NaN'::numeric AND source_ca_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_mg_ppm",
                    "source_mg_ppm <> 'NaN'::numeric AND source_mg_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_na_ppm",
                    "source_na_ppm <> 'NaN'::numeric AND source_na_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_cl_ppm",
                    "source_cl_ppm <> 'NaN'::numeric AND source_cl_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_so4_ppm",
                    "source_so4_ppm <> 'NaN'::numeric AND source_so4_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_hco3_ppm",
                    "source_hco3_ppm <> 'NaN'::numeric AND source_hco3_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_source_ph",
                    "source_ph <> 'NaN'::numeric AND source_ph >= 0 AND source_ph <= 14"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_ca_min_ppm",
                    "target_ca_min_ppm <> 'NaN'::numeric AND target_ca_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_ca_max_ppm",
                    "target_ca_max_ppm <> 'NaN'::numeric AND target_ca_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_mg_min_ppm",
                    "target_mg_min_ppm <> 'NaN'::numeric AND target_mg_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_mg_max_ppm",
                    "target_mg_max_ppm <> 'NaN'::numeric AND target_mg_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_na_min_ppm",
                    "target_na_min_ppm <> 'NaN'::numeric AND target_na_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_na_max_ppm",
                    "target_na_max_ppm <> 'NaN'::numeric AND target_na_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_cl_min_ppm",
                    "target_cl_min_ppm <> 'NaN'::numeric AND target_cl_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_cl_max_ppm",
                    "target_cl_max_ppm <> 'NaN'::numeric AND target_cl_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_so4_min_ppm",
                    "target_so4_min_ppm <> 'NaN'::numeric AND target_so4_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_so4_max_ppm",
                    "target_so4_max_ppm <> 'NaN'::numeric AND target_so4_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_hco3_min_ppm",
                    "target_hco3_min_ppm <> 'NaN'::numeric AND target_hco3_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_target_hco3_max_ppm",
                    "target_hco3_max_ppm <> 'NaN'::numeric AND target_hco3_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_ca_ppm",
                    "predicted_ca_ppm <> 'NaN'::numeric AND predicted_ca_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_mg_ppm",
                    "predicted_mg_ppm <> 'NaN'::numeric AND predicted_mg_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_na_ppm",
                    "predicted_na_ppm <> 'NaN'::numeric AND predicted_na_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_cl_ppm",
                    "predicted_cl_ppm <> 'NaN'::numeric AND predicted_cl_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_so4_ppm",
                    "predicted_so4_ppm <> 'NaN'::numeric AND predicted_so4_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_predicted_hco3_ppm",
                    "predicted_hco3_ppm <> 'NaN'::numeric AND predicted_hco3_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_treatment_state",
                    "treatment_state IN ('NotCalculated', 'Calculated', 'UnknownSource', 'Incomplete')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_value_calculation_method",
                    "btrim(calculation_method) <> ''"
                );
                table.HasCheckConstraint("ck_brew_plan_water_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_ca_min_ppm_range",
                    "target_ca_min_ppm IS NULL OR target_ca_max_ppm IS NULL OR target_ca_min_ppm <= target_ca_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_mg_min_ppm_range",
                    "target_mg_min_ppm IS NULL OR target_mg_max_ppm IS NULL OR target_mg_min_ppm <= target_mg_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_na_min_ppm_range",
                    "target_na_min_ppm IS NULL OR target_na_max_ppm IS NULL OR target_na_min_ppm <= target_na_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_cl_min_ppm_range",
                    "target_cl_min_ppm IS NULL OR target_cl_max_ppm IS NULL OR target_cl_min_ppm <= target_cl_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_so4_min_ppm_range",
                    "target_so4_min_ppm IS NULL OR target_so4_max_ppm IS NULL OR target_so4_min_ppm <= target_so4_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_water_target_hco3_min_ppm_range",
                    "target_hco3_min_ppm IS NULL OR target_hco3_max_ppm IS NULL OR target_hco3_min_ppm <= target_hco3_max_ppm"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_water");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.WaterProfileId)
            .HasColumnName("water_profile_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.SourceName)
            .HasColumnName("source_name")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.VolumeMl)
            .HasColumnName("volume_ml")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceCaPpm)
            .HasColumnName("source_ca_ppm")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceMgPpm)
            .HasColumnName("source_mg_ppm")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceNaPpm)
            .HasColumnName("source_na_ppm")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceClPpm)
            .HasColumnName("source_cl_ppm")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceSo4Ppm)
            .HasColumnName("source_so4_ppm")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceHco3Ppm)
            .HasColumnName("source_hco3_ppm")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourcePh)
            .HasColumnName("source_ph")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetCaMinPpm)
            .HasColumnName("target_ca_min_ppm")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetCaMaxPpm)
            .HasColumnName("target_ca_max_ppm")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetMgMinPpm)
            .HasColumnName("target_mg_min_ppm")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetMgMaxPpm)
            .HasColumnName("target_mg_max_ppm")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetNaMinPpm)
            .HasColumnName("target_na_min_ppm")
            .HasColumnOrder(18)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetNaMaxPpm)
            .HasColumnName("target_na_max_ppm")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetClMinPpm)
            .HasColumnName("target_cl_min_ppm")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetClMaxPpm)
            .HasColumnName("target_cl_max_ppm")
            .HasColumnOrder(21)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetSo4MinPpm)
            .HasColumnName("target_so4_min_ppm")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetSo4MaxPpm)
            .HasColumnName("target_so4_max_ppm")
            .HasColumnOrder(23)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetHco3MinPpm)
            .HasColumnName("target_hco3_min_ppm")
            .HasColumnOrder(24)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetHco3MaxPpm)
            .HasColumnName("target_hco3_max_ppm")
            .HasColumnOrder(25)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedCaPpm)
            .HasColumnName("predicted_ca_ppm")
            .HasColumnOrder(26)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedMgPpm)
            .HasColumnName("predicted_mg_ppm")
            .HasColumnOrder(27)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedNaPpm)
            .HasColumnName("predicted_na_ppm")
            .HasColumnOrder(28)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedClPpm)
            .HasColumnName("predicted_cl_ppm")
            .HasColumnOrder(29)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedSo4Ppm)
            .HasColumnName("predicted_so4_ppm")
            .HasColumnOrder(30)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedHco3Ppm)
            .HasColumnName("predicted_hco3_ppm")
            .HasColumnOrder(31)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TreatmentState)
            .HasColumnName("treatment_state")
            .HasColumnOrder(32)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CalculationMethod)
            .HasColumnName("calculation_method")
            .HasColumnOrder(33)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(34).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(35)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(36)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_water_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_water_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewPlanId,
                    x.PlanRevisionId,
                    x.Kind,
                },
                "uq_brew_plan_water_group"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_water_group");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_plan_water_anchor_user_id_brew_plan_id_pla_7d5c8e37031e");
        builder
            .HasIndex(
                new[] { "UserId", "WaterProfileId" },
                "ix_brew_plan_water_ref_user_id_water_profile_id"
            )
            .HasDatabaseName("ix_brew_plan_water_ref_user_id_water_profile_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanWaterItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_water_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.BrewPlanWaterItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_water_user_id_brew_plan_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<WaterProfileRow>(x => x.WaterProfile)
            .WithMany(x => x.BrewPlanWaterItems)
            .HasForeignKey("UserId", "WaterProfileId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_water_user_id_water_profile_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewPlanWaterItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_plan_water_user_id_brew_plan_id_plan_revision_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
