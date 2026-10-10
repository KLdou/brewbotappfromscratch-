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

public sealed class BrewPlanRowConfiguration : IEntityTypeConfiguration<BrewPlanRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanRow> builder)
    {
        builder.ToTable(
            "brew_plan",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_plan_value_source_recipe_name",
                    "btrim(source_recipe_name) <> ''"
                );
                table.HasCheckConstraint("ck_brew_plan_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_value_status",
                    "status IN ('Draft', 'Planned', 'Started', 'Cancelled', 'Completed')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_value_schedule_time_zone",
                    "btrim(schedule_time_zone) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_value_schedule_precision",
                    "schedule_precision IN ('Unscheduled', 'Date', 'Instant')"
                );
                table.HasCheckConstraint("ck_brew_plan_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_plan_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_schedule",
                    "(schedule_precision = 'Unscheduled' AND scheduled_on IS NULL AND scheduled_at IS NULL AND schedule_time_zone IS NULL) OR (schedule_precision = 'Date' AND scheduled_on IS NOT NULL AND scheduled_at IS NULL AND schedule_time_zone IS NOT NULL) OR (schedule_precision = 'Instant' AND scheduled_on IS NOT NULL AND scheduled_at IS NOT NULL AND schedule_time_zone IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_frozen_revision",
                    "(frozen_at IS NULL) = (frozen_revision_id IS NULL) AND (frozen_revision_id IS NULL OR frozen_revision_id = current_revision_id)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.SourceRecipeVersionId)
            .HasColumnName("source_recipe_version_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.SourceRecipeName)
            .HasColumnName("source_recipe_name")
            .HasColumnOrder(3)
            .IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ScheduledOn)
            .HasColumnName("scheduled_on")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.ScheduledAt)
            .HasColumnName("scheduled_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ScheduleTimeZone)
            .HasColumnName("schedule_time_zone")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.SchedulePrecision)
            .HasColumnName("schedule_precision")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Unscheduled'");
        builder
            .Property(x => x.FrozenAt)
            .HasColumnName("frozen_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CurrentCalculationId)
            .HasColumnName("current_calculation_id")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(12).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(15)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(16)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CurrentRevisionId)
            .HasColumnName("current_revision_id")
            .HasColumnOrder(17)
            .IsRequired();
        builder
            .Property(x => x.FrozenRevisionId)
            .HasColumnName("frozen_revision_id")
            .HasColumnOrder(18)
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_brew_plan_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.Id,
                x.SourceRecipeVersionId,
            })
            .HasName("uq_brew_plan_anchor_user_id_id_source_recipe_version_id");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.Id,
                    x.FrozenRevisionId,
                },
                "uq_brew_plan_anchor_user_id_id_frozen_revision_id"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_anchor_user_id_id_frozen_revision_id");
        builder
            .HasIndex(new[] { "UserId", "Status", "UpdatedAt", "Id" }, "ix_brew_plan_viewer")
            .HasDatabaseName("ix_brew_plan_viewer")
            .HasFilter("archived_at IS NULL")
            .IsDescending(false, false, true, false);
        builder
            .HasIndex(
                new[] { "UserId", "ScheduledOn", "ScheduledAt", "Id" },
                "ix_brew_plan_schedule"
            )
            .HasDatabaseName("ix_brew_plan_schedule")
            .HasFilter("status IN ('Draft', 'Planned')")
            .IsDescending(false, true, true, false);
        builder
            .HasIndex(
                new[] { "UserId", "SourceRecipeVersionId" },
                "ix_brew_plan_ref_user_id_source_recipe_version_id"
            )
            .HasDatabaseName("ix_brew_plan_ref_user_id_source_recipe_version_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.BrewPlanItems)
            .HasForeignKey("UserId", "SourceRecipeVersionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_user_id_source_recipe_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevisionByUserIdIdCurrentRevisionId)
            .WithMany(x => x.BrewPlanByUserIdIdCurrentRevisionIdItems)
            .HasForeignKey("UserId", "Id", "CurrentRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_plan_user_id_id_current_revision_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevisionByUserIdIdFrozenRevisionId)
            .WithOne(x => x.BrewPlanByUserIdIdFrozenRevisionIdItem)
            .HasForeignKey<BrewPlanRow>("UserId", "Id", "FrozenRevisionId")
            .HasPrincipalKey<BrewPlanRevisionRow>("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_plan_user_id_id_frozen_revision_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewCalculationRow>(x => x.BrewCalculation)
            .WithMany(x => x.BrewPlanItems)
            .HasForeignKey("UserId", "Id", "CurrentRevisionId", "CurrentCalculationId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_plan_user_id_id_current_revision_id_curren_260c84b9b1d7")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
