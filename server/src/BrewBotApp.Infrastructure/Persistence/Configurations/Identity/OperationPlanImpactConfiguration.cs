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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Identity;

public sealed class OperationPlanImpactRowConfiguration
    : IEntityTypeConfiguration<OperationPlanImpactRow>
{
    public void Configure(EntityTypeBuilder<OperationPlanImpactRow> builder)
    {
        builder.ToTable(
            "operation_plan_impact",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_operation_plan_impact_value_reserved_reduction",
                    "reserved_reduction <> 'NaN'::numeric AND reserved_reduction >= 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_plan_impact_value_resulting_deficit",
                    "resulting_deficit <> 'NaN'::numeric AND resulting_deficit >= 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_operation_plan_impact");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.ReservationId)
            .HasColumnName("reservation_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.ReservedReduction)
            .HasColumnName("reserved_reduction")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.ResultingDeficit)
            .HasColumnName("resulting_deficit")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_operation_plan_impact_owner")
            .IsUnique()
            .HasDatabaseName("uq_operation_plan_impact_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.OperationId,
                    x.ReservationId,
                },
                "uq_operation_plan_impact_reservation"
            )
            .IsUnique()
            .HasDatabaseName("uq_operation_plan_impact_reservation");
        builder
            .HasIndex(
                new[] { "UserId", "ReservationId" },
                "ix_operation_plan_impact_ref_user_id_reservation_id"
            )
            .HasDatabaseName("ix_operation_plan_impact_ref_user_id_reservation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.OperationPlanImpactItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_operation_plan_impact_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.OperationPlanImpactItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_plan_impact_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryReservationRow>(x => x.InventoryReservation)
            .WithMany(x => x.OperationPlanImpactItems)
            .HasForeignKey("UserId", "ReservationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_plan_impact_user_id_reservation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
