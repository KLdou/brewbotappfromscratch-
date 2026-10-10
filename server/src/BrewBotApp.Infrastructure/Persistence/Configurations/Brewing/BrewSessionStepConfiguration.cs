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

public sealed class BrewSessionStepRowConfiguration : IEntityTypeConfiguration<BrewSessionStepRow>
{
    public void Configure(EntityTypeBuilder<BrewSessionStepRow> builder)
    {
        builder.ToTable(
            "brew_session_step",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_session_step_value_kind",
                    "kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_step_value_name_snapshot",
                    "btrim(name_snapshot) <> ''"
                );
                table.HasCheckConstraint("ck_brew_session_step_value_position", "position >= 0");
                table.HasCheckConstraint(
                    "ck_brew_session_step_value_status",
                    "status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')"
                );
                table.HasCheckConstraint("ck_brew_session_step_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_session_step_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_step_not_self",
                    "parent_step_id IS NULL OR parent_step_id <> id"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_session_step");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.PlanStepId)
            .HasColumnName("plan_step_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.ParentStepId)
            .HasColumnName("parent_step_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.NameSnapshot)
            .HasColumnName("name_snapshot")
            .HasColumnOrder(7)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(8).IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.EstimatedStartAt)
            .HasColumnName("estimated_start_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.EstimatedEndAt)
            .HasColumnName("estimated_end_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ActualStartAt)
            .HasColumnName("actual_start_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ActualEndAt)
            .HasColumnName("actual_end_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ConfirmedAt)
            .HasColumnName("confirmed_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(15).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(16)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(17)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(18)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(19)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_session_step_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_session_step_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_brew_session_step_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId" },
                "ix_brew_session_step_ref_user_id_brew_plan_id_plan_c72d2f6416e5"
            )
            .HasDatabaseName("ix_brew_session_step_ref_user_id_brew_plan_id_plan_c72d2f6416e5");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "PlanStepId" },
                "ix_brew_session_step_ref_user_id_brew_plan_id_plan_af72448b0c37"
            )
            .HasDatabaseName("ix_brew_session_step_ref_user_id_brew_plan_id_plan_af72448b0c37");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "ParentStepId" },
                "ix_brew_session_step_ref_user_id_brew_session_id_parent_step_id"
            )
            .HasDatabaseName("ix_brew_session_step_ref_user_id_brew_session_id_parent_step_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewSessionStepItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_session_step_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewSessionStepItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_session_step_user_id_brew_plan_id_plan_rev_7e843b744d38")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanStepRow>(x => x.BrewPlanStep)
            .WithMany(x => x.BrewSessionStepItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "PlanStepId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_session_step_user_id_brew_plan_id_plan_rev_16a4c02beda6")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStep)
            .WithMany(x => x.BrewSessionStepItems)
            .HasForeignKey("UserId", "BrewSessionId", "ParentStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_session_step_user_id_brew_session_id_parent_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
