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

public sealed class BrewMeasurementSelectionRowConfiguration
    : IEntityTypeConfiguration<BrewMeasurementSelectionRow>
{
    public void Configure(EntityTypeBuilder<BrewMeasurementSelectionRow> builder)
    {
        builder.ToTable(
            "brew_measurement_selection",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_measurement_selection_value_role",
                    "role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')"
                );
                table.HasCheckConstraint(
                    "ck_brew_measurement_selection_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_measurement_selection");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Role)
            .HasColumnName("role")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.MeasurementId)
            .HasColumnName("measurement_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(8)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_measurement_selection_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_measurement_selection_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewSessionId,
                    x.Role,
                },
                "uq_brew_measurement_selection_role"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_measurement_selection_role");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_brew_measurement_selection_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_brew_measurement_selection_ref_user_id_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "MeasurementId" },
                "ix_brew_measurement_selection_ref_user_id_brew_ses_c141e32a3f95"
            )
            .HasDatabaseName("ix_brew_measurement_selection_ref_user_id_brew_ses_c141e32a3f95");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewMeasurementSelectionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_measurement_selection_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.BrewMeasurementSelectionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_measurement_selection_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewMeasurementRow>(x => x.BrewMeasurement)
            .WithMany(x => x.BrewMeasurementSelectionItems)
            .HasForeignKey("UserId", "BrewSessionId", "MeasurementId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_measurement_selection_user_id_brew_session_1b6c08fe1c95")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
