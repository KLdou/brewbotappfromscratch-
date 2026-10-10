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

public sealed class BrewEquipmentUseRowConfiguration : IEntityTypeConfiguration<BrewEquipmentUseRow>
{
    public void Configure(EntityTypeBuilder<BrewEquipmentUseRow> builder)
    {
        builder.ToTable(
            "brew_equipment_use",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_brew_equipment_use_value_role", "btrim(role) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_equipment_use_value_name_snapshot",
                    "btrim(name_snapshot) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_equipment_use_value_capacity_ml",
                    "capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0"
                );
                table.HasCheckConstraint("ck_brew_equipment_use_value_watts", "watts >= 1");
                table.HasCheckConstraint(
                    "ck_brew_equipment_use_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_equipment_use_end",
                    "(ended_at IS NULL) = (end_event_id IS NULL) AND (ended_at IS NULL OR ended_at >= started_at)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_equipment_use");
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
            .Property(x => x.PlanEquipmentId)
            .HasColumnName("plan_equipment_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.EquipmentId)
            .HasColumnName("equipment_id")
            .HasColumnOrder(5)
            .IsRequired();
        builder.Property(x => x.Role).HasColumnName("role").HasColumnOrder(6).IsRequired();
        builder
            .Property(x => x.NameSnapshot)
            .HasColumnName("name_snapshot")
            .HasColumnOrder(7)
            .IsRequired();
        builder
            .Property(x => x.CapacityMl)
            .HasColumnName("capacity_ml")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder.Property(x => x.Watts).HasColumnName("watts").HasColumnOrder(9).IsRequired(false);
        builder
            .Property(x => x.StartedAt)
            .HasColumnName("started_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.EndedAt)
            .HasColumnName("ended_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.EndEventId)
            .HasColumnName("end_event_id")
            .HasColumnOrder(12)
            .IsRequired(false);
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
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(16)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_equipment_use_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_equipment_use_owner");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId", "StartedAt" },
                "ix_brew_equipment_use_occupied"
            )
            .HasDatabaseName("ix_brew_equipment_use_occupied")
            .HasFilter("ended_at IS NULL");
        builder
            .HasIndex(
                new[] { "UserId", "EquipmentId" },
                "ix_brew_equipment_use_ref_user_id_equipment_id"
            )
            .HasDatabaseName("ix_brew_equipment_use_ref_user_id_equipment_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId" },
                "ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_05e5330dd066"
            )
            .HasDatabaseName("ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_05e5330dd066");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "PlanEquipmentId" },
                "ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_fd4283992be3"
            )
            .HasDatabaseName("ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_fd4283992be3");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "EndEventId" },
                "ix_brew_equipment_use_ref_user_id_brew_session_id_end_event_id"
            )
            .HasDatabaseName("ix_brew_equipment_use_ref_user_id_brew_session_id_end_event_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewEquipmentUseItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_equipment_use_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentRow>(x => x.Equipment)
            .WithMany(x => x.BrewEquipmentUseItems)
            .HasForeignKey("UserId", "EquipmentId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_equipment_use_user_id_equipment_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewEquipmentUseItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "BrewSessionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_equipment_use_user_id_brew_plan_id_plan_re_95c30e23ed4c")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanEquipmentRow>(x => x.BrewPlanEquipment)
            .WithMany(x => x.BrewEquipmentUseItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "PlanEquipmentId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_equipment_use_user_id_brew_plan_id_plan_re_b2d4f5e07855")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewEventRow>(x => x.BrewEvent)
            .WithMany(x => x.BrewEquipmentUseItems)
            .HasForeignKey("UserId", "BrewSessionId", "EndEventId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_equipment_use_user_id_brew_session_id_end_event_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
