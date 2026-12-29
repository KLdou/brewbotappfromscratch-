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

public sealed class BrewSessionRowConfiguration : IEntityTypeConfiguration<BrewSessionRow>
{
    public void Configure(EntityTypeBuilder<BrewSessionRow> builder)
    {
        builder.ToTable(
            "brew_session",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_brew_session_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_session_value_status",
                    "status IN ('Brewing', 'Fermenting', 'Packaging', 'Completed', 'Cancelled')"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_value_internal_notes",
                    "btrim(internal_notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_value_public_notes",
                    "btrim(public_notes) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_session_terminal_times",
                    "(status = 'Completed') = (completed_at IS NOT NULL) AND (status = 'Cancelled') = (cancelled_at IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_session");
        builder
            .Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnOrder(0)
            .IsRequired()
            .ValueGeneratedOnAdd();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(3).IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.StartedAt)
            .HasColumnName("started_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.CompletedAt)
            .HasColumnName("completed_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CancelledAt)
            .HasColumnName("cancelled_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.RemindersEnabled)
            .HasColumnName("reminders_enabled")
            .HasColumnOrder(8)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.CurrentCalculationId)
            .HasColumnName("current_calculation_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.InternalNotes)
            .HasColumnName("internal_notes")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.PublicNotes)
            .HasColumnName("public_notes")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(14)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(16)
            .IsRequired();
        builder
            .Property(x => x.BoilStepId)
            .HasColumnName("boil_step_id")
            .HasColumnOrder(17)
            .IsRequired(false);
        builder
            .Property(x => x.MashInStepId)
            .HasColumnName("mash_in_step_id")
            .HasColumnOrder(18)
            .IsRequired(false);
        builder
            .Property(x => x.MashOutStepId)
            .HasColumnName("mash_out_step_id")
            .HasColumnOrder(19)
            .IsRequired(false);
        builder
            .Property(x => x.GravityCheckStepId)
            .HasColumnName("gravity_check_step_id")
            .HasColumnOrder(20)
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_brew_session_owner");
        builder
            .HasIndex(x => new { x.UserId, x.BrewPlanId }, "uq_brew_session_one_per_plan")
            .IsUnique()
            .HasDatabaseName("uq_brew_session_one_per_plan");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.PlanRevisionId,
                x.Id,
            })
            .HasName("uq_brew_session_anchor_user_id_brew_plan_id_plan_revision_id_id");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.Id,
            })
            .HasName("uq_brew_session_anchor_user_id_brew_plan_id_id");
        builder
            .HasIndex(new[] { "UserId", "Status", "UpdatedAt", "Id" }, "ix_brew_session_viewer")
            .HasDatabaseName("ix_brew_session_viewer")
            .HasFilter("archived_at IS NULL")
            .IsDescending(false, false, true, false);
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewSessionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_session_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithOne(x => x.BrewSessionItem)
            .HasForeignKey<BrewSessionRow>("UserId", "BrewPlanId")
            .HasPrincipalKey<BrewPlanRow>("UserId", "Id")
            .HasConstraintName("fk_brew_session_user_id_brew_plan_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewCalculationRow>(x => x.BrewCalculation)
            .WithMany(x => x.BrewSessionItems)
            .HasForeignKey("UserId", "CurrentCalculationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_session_user_id_id_current_calculation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStepByUserIdIdBoilStepId)
            .WithMany(x => x.BrewSessionByUserIdIdBoilStepIdItems)
            .HasForeignKey("UserId", "Id", "BoilStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_session_user_id_id_boil_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStepByUserIdIdMashInStepId)
            .WithMany(x => x.BrewSessionByUserIdIdMashInStepIdItems)
            .HasForeignKey("UserId", "Id", "MashInStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_session_user_id_id_mash_in_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStepByUserIdIdMashOutStepId)
            .WithMany(x => x.BrewSessionByUserIdIdMashOutStepIdItems)
            .HasForeignKey("UserId", "Id", "MashOutStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_session_user_id_id_mash_out_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStepByUserIdIdGravityCheckStepId)
            .WithMany(x => x.BrewSessionByUserIdIdGravityCheckStepIdItems)
            .HasForeignKey("UserId", "Id", "GravityCheckStepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_session_user_id_id_gravity_check_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
