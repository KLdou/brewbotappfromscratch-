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

public sealed class RecipeStepRowConfiguration : IEntityTypeConfiguration<RecipeStepRow>
{
    public void Configure(EntityTypeBuilder<RecipeStepRow> builder)
    {
        builder.ToTable(
            "recipe_step",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_recipe_step_value_kind",
                    "kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')"
                );
                table.HasCheckConstraint("ck_recipe_step_value_position", "position >= 0");
                table.HasCheckConstraint("ck_recipe_step_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_recipe_step_value_description",
                    "btrim(description) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_duration_seconds",
                    "duration_seconds >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_relative_offset_seconds",
                    "relative_offset_seconds >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_temperature_min_c",
                    "temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_temperature_max_c",
                    "temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_ph_min",
                    "ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_ph_max",
                    "ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_value_expected_measurement",
                    "expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_temperature_min_c_range",
                    "temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_ph_min_range",
                    "ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max"
                );
                table.HasCheckConstraint(
                    "ck_recipe_step_not_self",
                    "parent_step_id IS NULL OR parent_step_id <> id"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_recipe_step");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.RecipeVersionId)
            .HasColumnName("recipe_version_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.ParentStepId)
            .HasColumnName("parent_step_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.IngredientId)
            .HasColumnName("ingredient_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(6).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(7).IsRequired();
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.DurationSeconds)
            .HasColumnName("duration_seconds")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.RelativeOffsetSeconds)
            .HasColumnName("relative_offset_seconds")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.TemperatureMinC)
            .HasColumnName("temperature_min_c")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TemperatureMaxC)
            .HasColumnName("temperature_max_c")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PhMin)
            .HasColumnName("ph_min")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.PhMax)
            .HasColumnName("ph_max")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExpectedMeasurement)
            .HasColumnName("expected_measurement")
            .HasColumnOrder(15)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(16)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_recipe_step_owner")
            .IsUnique()
            .HasDatabaseName("uq_recipe_step_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.RecipeVersionId,
                x.Id,
            })
            .HasName("uq_recipe_step_anchor_user_id_recipe_version_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "RecipeVersionId", "ParentStepId" },
                "ix_recipe_step_ref_user_id_recipe_version_id_parent_step_id"
            )
            .HasDatabaseName("ix_recipe_step_ref_user_id_recipe_version_id_parent_step_id");
        builder
            .HasIndex(
                new[] { "UserId", "RecipeVersionId", "IngredientId" },
                "ix_recipe_step_ref_user_id_recipe_version_id_ingredient_id"
            )
            .HasDatabaseName("ix_recipe_step_ref_user_id_recipe_version_id_ingredient_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.RecipeStepItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_step_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.RecipeStepItems)
            .HasForeignKey("UserId", "RecipeVersionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_recipe_step_user_id_recipe_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeStepRow>(x => x.RecipeStep)
            .WithMany(x => x.RecipeStepItems)
            .HasForeignKey("UserId", "RecipeVersionId", "ParentStepId")
            .HasPrincipalKey("UserId", "RecipeVersionId", "Id")
            .HasConstraintName("fk_recipe_step_user_id_recipe_version_id_parent_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeIngredientRow>(x => x.RecipeIngredient)
            .WithMany(x => x.RecipeStepItems)
            .HasForeignKey("UserId", "RecipeVersionId", "IngredientId")
            .HasPrincipalKey("UserId", "RecipeVersionId", "Id")
            .HasConstraintName("fk_recipe_step_user_id_recipe_version_id_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
