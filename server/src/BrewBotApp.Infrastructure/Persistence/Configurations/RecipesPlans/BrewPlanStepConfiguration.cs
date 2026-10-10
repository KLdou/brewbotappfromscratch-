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

public sealed class BrewPlanStepRowConfiguration : IEntityTypeConfiguration<BrewPlanStepRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanStepRow> builder)
    {
        builder.ToTable(
            "brew_plan_step",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_kind",
                    "kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')"
                );
                table.HasCheckConstraint("ck_brew_plan_step_value_position", "position >= 0");
                table.HasCheckConstraint("ck_brew_plan_step_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_description",
                    "btrim(description) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_duration_seconds",
                    "duration_seconds >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_relative_offset_seconds",
                    "relative_offset_seconds >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_temperature_min_c",
                    "temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_temperature_max_c",
                    "temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_ph_min",
                    "ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_ph_max",
                    "ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_value_expected_measurement",
                    "expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_temperature_min_c_range",
                    "temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_ph_min_range",
                    "ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_step_not_self",
                    "parent_step_id IS NULL OR parent_step_id <> id"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_step");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.SourceRecipeVersionId)
            .HasColumnName("source_recipe_version_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.SourceStepId)
            .HasColumnName("source_step_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.ParentStepId)
            .HasColumnName("parent_step_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.IngredientId)
            .HasColumnName("ingredient_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(8).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(9).IsRequired();
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.DurationSeconds)
            .HasColumnName("duration_seconds")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.RelativeOffsetSeconds)
            .HasColumnName("relative_offset_seconds")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .Property(x => x.TemperatureMinC)
            .HasColumnName("temperature_min_c")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TemperatureMaxC)
            .HasColumnName("temperature_max_c")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PhMin)
            .HasColumnName("ph_min")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PhMax)
            .HasColumnName("ph_max")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExpectedMeasurement)
            .HasColumnName("expected_measurement")
            .HasColumnOrder(17)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(18)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(19)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_step_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_step_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_plan_step_anchor_user_id_brew_plan_id_plan_62dadaf8a052");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "SourceRecipeVersionId" },
                "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_146763173cb0"
            )
            .HasDatabaseName("ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_146763173cb0");
        builder
            .HasIndex(
                new[] { "UserId", "SourceRecipeVersionId", "SourceStepId" },
                "ix_brew_plan_step_ref_user_id_source_recipe_versio_07e1661c2f6d"
            )
            .HasDatabaseName("ix_brew_plan_step_ref_user_id_source_recipe_versio_07e1661c2f6d");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "ParentStepId" },
                "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_a3c696d9884c"
            )
            .HasDatabaseName("ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_a3c696d9884c");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "IngredientId" },
                "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_c705b9c12283"
            )
            .HasDatabaseName("ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_c705b9c12283");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanStepItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_step_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewPlanStepItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "SourceRecipeVersionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id", "SourceRecipeVersionId")
            .HasConstraintName("fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_625dcf84d1f1")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeStepRow>(x => x.RecipeStep)
            .WithMany(x => x.BrewPlanStepItems)
            .HasForeignKey("UserId", "SourceRecipeVersionId", "SourceStepId")
            .HasPrincipalKey("UserId", "RecipeVersionId", "Id")
            .HasConstraintName("fk_brew_plan_step_user_id_source_recipe_version_id_98cdc871d28d")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanStepRow>(x => x.BrewPlanStep)
            .WithMany(x => x.BrewPlanStepItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "ParentStepId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3846fe191a3f")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanIngredientRow>(x => x.BrewPlanIngredient)
            .WithMany(x => x.BrewPlanStepItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "IngredientId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3f6506d147b0")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
