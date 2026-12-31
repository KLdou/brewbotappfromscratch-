using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class AiQuotaReservationRowConfiguration
    : IEntityTypeConfiguration<AiQuotaReservationRow>
{
    public void Configure(EntityTypeBuilder<AiQuotaReservationRow> builder)
    {
        builder.ToTable(
            "ai_quota_reservation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_id",
                    "id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_user_id",
                    "user_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_correlation_id",
                    "correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_resource",
                    "resource IN ('Tokens', 'AudioSeconds')"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_reserved_units",
                    "reserved_units > 0"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_charged_units",
                    "charged_units IS NULL OR charged_units >= 0"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_ai_quota_reservation_timestamps",
                    "updated_at >= created_at"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_ai_quota_reservation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.UsageDay)
            .HasColumnName("usage_day")
            .HasColumnOrder(3)
            .HasColumnType("date")
            .IsRequired();
        builder
            .Property(x => x.Resource)
            .HasColumnName("resource")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ReservedUnits)
            .HasColumnName("reserved_units")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.ChargedUnits)
            .HasColumnName("charged_units")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(9)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_ai_quota_reservation_owner")
            .IsUnique()
            .HasDatabaseName("uq_ai_quota_reservation_owner");
        builder
            .HasIndex(
                new[] { "UserId", "UsageDay", "Resource" },
                "ix_ai_quota_reservation_usage_day"
            )
            .HasDatabaseName("ix_ai_quota_reservation_usage_day");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.AiQuotaReservationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_ai_quota_reservation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
