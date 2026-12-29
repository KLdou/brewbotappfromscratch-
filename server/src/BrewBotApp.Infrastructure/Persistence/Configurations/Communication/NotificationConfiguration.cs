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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class NotificationRowConfiguration : IEntityTypeConfiguration<NotificationRow>
{
    public void Configure(EntityTypeBuilder<NotificationRow> builder)
    {
        builder.ToTable(
            "notification",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_notification_value_kind",
                    "kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom', 'WaterSalts', 'BoilGravity', 'FinalWortGravity', 'IodineTest')"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_deduplication_key",
                    "btrim(deduplication_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_delay_seconds",
                    "delay_seconds >= 0"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_schedule_generation",
                    "schedule_generation >= 1"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_repeat_seconds",
                    "repeat_seconds >= 1"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_status",
                    "status IN ('Pending', 'Sent', 'Acknowledged', 'Failed', 'Superseded', 'Cancelled')"
                );
                table.HasCheckConstraint(
                    "ck_notification_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_notification_mash_ph_delay",
                    "kind <> 'MashPh' OR (basis_actual_start_at IS NOT NULL AND step_id IS NOT NULL AND delay_seconds IS NOT NULL AND delay_seconds BETWEEN 600 AND 1200)"
                );
                table.HasCheckConstraint(
                    "ck_notification_step_session",
                    "step_id IS NULL OR brew_session_id IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_notification_session_plan",
                    "brew_session_id IS NULL OR brew_plan_id IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_notification_checkpoint_target",
                    "(kind <> 'WaterSalts' OR (brew_session_id IS NOT NULL AND step_id IS NULL)) AND (kind NOT IN ('BoilGravity', 'FinalWortGravity', 'IodineTest') OR step_id IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_notification");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(2)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.StepId)
            .HasColumnName("step_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.DeduplicationKey)
            .HasColumnName("deduplication_key")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.PlannedAt)
            .HasColumnName("planned_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.BasisActualStartAt)
            .HasColumnName("basis_actual_start_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.DelaySeconds)
            .HasColumnName("delay_seconds")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.ScheduleGeneration)
            .HasColumnName("schedule_generation")
            .HasColumnOrder(10)
            .IsRequired()
            .HasDefaultValueSql("1");
        builder
            .Property(x => x.RepeatSeconds)
            .HasColumnName("repeat_seconds")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(12)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.AcknowledgedAt)
            .HasColumnName("acknowledged_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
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
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_notification_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.DeduplicationKey,
                    x.ScheduleGeneration,
                },
                "uq_notification_logical"
            )
            .IsUnique()
            .HasDatabaseName("uq_notification_logical");
        builder
            .HasIndex(new[] { "UserId", "Status", "PlannedAt", "Id" }, "ix_notification_owner_due")
            .HasDatabaseName("ix_notification_owner_due");
        builder
            .HasIndex(new[] { "PlannedAt", "Id" }, "ix_notification_due")
            .HasDatabaseName("ix_notification_due")
            .HasFilter("status = 'Pending'");
        builder
            .HasIndex(new[] { "UserId", "BrewPlanId" }, "ix_notification_ref_user_id_brew_plan_id")
            .HasDatabaseName("ix_notification_ref_user_id_brew_plan_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId" },
                "ix_notification_ref_user_id_brew_session_id"
            )
            .HasDatabaseName("ix_notification_ref_user_id_brew_session_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "StepId" },
                "ix_notification_ref_user_id_brew_session_id_step_id"
            )
            .HasDatabaseName("ix_notification_ref_user_id_brew_session_id_step_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "BrewSessionId" },
                "ix_notification_ref_user_id_brew_plan_id_brew_session_id"
            )
            .HasDatabaseName("ix_notification_ref_user_id_brew_plan_id_brew_session_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.NotificationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_notification_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.NotificationItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_notification_user_id_brew_plan_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSessionByUserIdBrewSessionId)
            .WithMany(x => x.NotificationByUserIdBrewSessionIdItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_notification_user_id_brew_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStep)
            .WithMany(x => x.NotificationItems)
            .HasForeignKey("UserId", "BrewSessionId", "StepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_notification_user_id_brew_session_id_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSessionByUserIdBrewPlanIdBrewSessionId)
            .WithMany(x => x.NotificationByUserIdBrewPlanIdBrewSessionIdItems)
            .HasForeignKey("UserId", "BrewPlanId", "BrewSessionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_notification_user_id_brew_plan_id_brew_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
