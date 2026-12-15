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

public sealed class BrewCalculationRowConfiguration : IEntityTypeConfiguration<BrewCalculationRow>
{
    public void Configure(EntityTypeBuilder<BrewCalculationRow> builder)
    {
        builder.ToTable(
            "brew_calculation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_scope",
                    "scope IN ('Plan', 'ActualForecast', 'ActualResult')"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_plan_version",
                    "plan_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_session_version",
                    "session_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_engine_version",
                    "btrim(engine_version) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_ibu_method",
                    "btrim(ibu_method) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_ibu_formula_version",
                    "btrim(ibu_formula_version) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_abv_method",
                    "btrim(abv_method) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_abv_formula_version",
                    "btrim(abv_formula_version) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_effective_efficiency_percent",
                    "effective_efficiency_percent <> 'NaN'::numeric AND effective_efficiency_percent >= 0 AND effective_efficiency_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_effective_efficiency_basis",
                    "effective_efficiency_basis IN ('MashExtraction', 'IntoFermenter')"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_efficiency_source",
                    "efficiency_source IN ('Policy', 'Explicit', 'ObservedCurrent', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_pre_boil_ml",
                    "pre_boil_ml <> 'NaN'::numeric AND pre_boil_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_post_boil_ml",
                    "post_boil_ml <> 'NaN'::numeric AND post_boil_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_into_fermenter_ml",
                    "into_fermenter_ml <> 'NaN'::numeric AND into_fermenter_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_packaged_ml",
                    "packaged_ml <> 'NaN'::numeric AND packaged_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_predicted_into_fermenter_ml",
                    "predicted_into_fermenter_ml <> 'NaN'::numeric AND predicted_into_fermenter_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_ibu",
                    "ibu <> 'NaN'::numeric AND ibu >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_og_brix",
                    "og_brix <> 'NaN'::numeric AND og_brix >= 0 AND og_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_fg_brix",
                    "fg_brix <> 'NaN'::numeric AND fg_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_abv_percent",
                    "abv_percent <> 'NaN'::numeric AND abv_percent >= 0 AND abv_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_scope",
                    "(scope = 'Plan') = (brew_session_id IS NULL) AND (brew_session_id IS NULL) = (session_version IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_effective_efficiency",
                    "(effective_efficiency_percent IS NULL) = (effective_efficiency_basis IS NULL) AND (efficiency_source = 'Unknown') = (effective_efficiency_percent IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_boil_step_version",
                    "boil_step_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_value_boil_step_status",
                    "boil_step_status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')"
                );
                table.HasCheckConstraint(
                    "ck_brew_calculation_boil_step_snapshot",
                    "(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL AND boil_started_at IS NULL AND boil_ended_at IS NULL) OR (scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_calculation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.Scope)
            .HasColumnName("scope")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.PlanVersion)
            .HasColumnName("plan_version")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.SessionVersion)
            .HasColumnName("session_version")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.CalculationPolicyId)
            .HasColumnName("calculation_policy_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.EngineVersion)
            .HasColumnName("engine_version")
            .HasColumnOrder(8)
            .IsRequired();
        builder
            .Property(x => x.IbuMethod)
            .HasColumnName("ibu_method")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.IbuFormulaVersion)
            .HasColumnName("ibu_formula_version")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.AbvMethod)
            .HasColumnName("abv_method")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.AbvFormulaVersion)
            .HasColumnName("abv_formula_version")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveEfficiencyPercent)
            .HasColumnName("effective_efficiency_percent")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EffectiveEfficiencyBasis)
            .HasColumnName("effective_efficiency_basis")
            .HasColumnOrder(14)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.EfficiencySource)
            .HasColumnName("efficiency_source")
            .HasColumnOrder(15)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.PreBoilMl)
            .HasColumnName("pre_boil_ml")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PostBoilMl)
            .HasColumnName("post_boil_ml")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.IntoFermenterMl)
            .HasColumnName("into_fermenter_ml")
            .HasColumnOrder(18)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PackagedMl)
            .HasColumnName("packaged_ml")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PredictedIntoFermenterMl)
            .HasColumnName("predicted_into_fermenter_ml")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.Ibu)
            .HasColumnName("ibu")
            .HasColumnOrder(21)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbc)
            .HasColumnName("color_ebc")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.OgBrix)
            .HasColumnName("og_brix")
            .HasColumnOrder(23)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.FgBrix)
            .HasColumnName("fg_brix")
            .HasColumnOrder(24)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.AbvPercent)
            .HasColumnName("abv_percent")
            .HasColumnOrder(25)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.MissingInputCodes)
            .HasColumnName("missing_input_codes")
            .HasColumnOrder(26)
            .HasColumnType("text[]")
            .IsRequired()
            .HasDefaultValueSql("'{}'::text[]");
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(27)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(28)
            .IsRequired();
        builder
            .Property(x => x.BoilStepId)
            .HasColumnName("boil_step_id")
            .HasColumnOrder(29)
            .IsRequired(false);
        builder
            .Property(x => x.BoilStepVersion)
            .HasColumnName("boil_step_version")
            .HasColumnOrder(30)
            .IsRequired(false);
        builder
            .Property(x => x.BoilStepStatus)
            .HasColumnName("boil_step_status")
            .HasColumnOrder(31)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.BoilStartedAt)
            .HasColumnName("boil_started_at")
            .HasColumnOrder(32)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.BoilEndedAt)
            .HasColumnName("boil_ended_at")
            .HasColumnOrder(33)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_brew_calculation_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_calculation_anchor_user_id_brew_plan_id_pl_f3f29695167c");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewSessionId,
                    x.Id,
                },
                "uq_brew_calculation_anchor_user_id_brew_session_id_id"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_calculation_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "CalculationPolicyId" },
                "ix_brew_calculation_ref_calculation_policy_id"
            )
            .HasDatabaseName("ix_brew_calculation_ref_calculation_policy_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId" },
                "ix_brew_calculation_ref_user_id_brew_plan_id_plan__a220783fe2f5"
            )
            .HasDatabaseName("ix_brew_calculation_ref_user_id_brew_plan_id_plan__a220783fe2f5");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "Scope", "CreatedAt", "Id" },
                "ix_brew_calculation_history"
            )
            .HasDatabaseName("ix_brew_calculation_history")
            .IsDescending(false, false, false, true, true);
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "BoilStepId" },
                "ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id"
            )
            .HasDatabaseName("ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_calculation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_calculation_user_id_brew_plan_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CalculationPolicyRow>(x => x.CalculationPolicy)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("CalculationPolicyId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_calculation_calculation_policy_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_calculation_user_id_brew_plan_id_plan_revision_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_calculation_user_id_brew_plan_id_plan_revi_be37c80eb3b6")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStep)
            .WithMany(x => x.BrewCalculationItems)
            .HasForeignKey("UserId", "BrewSessionId", "BoilStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_calculation_user_id_brew_session_id_boil_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
