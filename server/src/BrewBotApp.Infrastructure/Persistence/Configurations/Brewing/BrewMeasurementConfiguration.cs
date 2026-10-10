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

public sealed class BrewMeasurementRowConfiguration : IEntityTypeConfiguration<BrewMeasurementRow>
{
    public void Configure(EntityTypeBuilder<BrewMeasurementRow> builder)
    {
        builder.ToTable(
            "brew_measurement",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_measurement_value_kind",
                    "kind IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_brew_measurement_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_measurement");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CurrentRevisionId)
            .HasColumnName("current_revision_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(7)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_measurement_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_measurement_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_brew_measurement_anchor_user_id_brew_session_id_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewMeasurementItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_measurement_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewMeasurementItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_measurement_user_id_brew_session_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementRevisionRow>(x => x.MeasurementRevision)
            .WithMany(x => x.BrewMeasurementItems)
            .HasForeignKey("UserId", "Id", "CurrentRevisionId")
            .HasPrincipalKey("UserId", "MeasurementId", "Id")
            .HasConstraintName("fk_brew_measurement_user_id_id_current_revision_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
