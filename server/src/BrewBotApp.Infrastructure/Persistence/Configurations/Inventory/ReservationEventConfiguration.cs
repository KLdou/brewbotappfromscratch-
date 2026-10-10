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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Inventory;

public sealed class ReservationEventRowConfiguration : IEntityTypeConfiguration<ReservationEventRow>
{
    public void Configure(EntityTypeBuilder<ReservationEventRow> builder)
    {
        builder.ToTable(
            "reservation_event",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_reservation_event_value_reserved_delta",
                    "reserved_delta <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_reservation_event_value_fulfilled_delta",
                    "fulfilled_delta <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_reservation_event_value_reason",
                    "btrim(reason) <> ''"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_reservation_event");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.ReservationId)
            .HasColumnName("reservation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.ReservedDelta)
            .HasColumnName("reserved_delta")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.FulfilledDelta)
            .HasColumnName("fulfilled_delta")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasColumnOrder(6).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_reservation_event_owner")
            .IsUnique()
            .HasDatabaseName("uq_reservation_event_owner");
        builder
            .HasIndex(
                new[] { "UserId", "ReservationId" },
                "ix_reservation_event_ref_user_id_reservation_id"
            )
            .HasDatabaseName("ix_reservation_event_ref_user_id_reservation_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_reservation_event_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_reservation_event_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ReservationEventItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_reservation_event_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryReservationRow>(x => x.InventoryReservation)
            .WithMany(x => x.ReservationEventItems)
            .HasForeignKey("UserId", "ReservationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_reservation_event_user_id_reservation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.ReservationEventItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_reservation_event_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
