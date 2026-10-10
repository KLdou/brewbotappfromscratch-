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

public sealed class BrewEventRowConfiguration : IEntityTypeConfiguration<BrewEventRow>
{
    public void Configure(EntityTypeBuilder<BrewEventRow> builder)
    {
        builder.ToTable(
            "brew_event",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_brew_event_value_kind", "btrim(kind) <> ''");
                table.HasCheckConstraint(
                    "ck_brew_event_value_description",
                    "btrim(description) <> ''"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_event");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.OccurredAt)
            .HasColumnName("occurred_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.StepId)
            .HasColumnName("step_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.UsageId)
            .HasColumnName("usage_id")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.MeasurementId)
            .HasColumnName("measurement_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.Metadata)
            .HasColumnName("metadata")
            .HasColumnOrder(10)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_event_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_event_owner");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewSessionId,
                x.Id,
            })
            .HasName("uq_brew_event_anchor_user_id_brew_session_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "CreatedAt", "Id" },
                "ix_brew_event_timeline"
            )
            .HasDatabaseName("ix_brew_event_timeline");
        builder
            .HasIndex(new[] { "UserId", "OperationId" }, "ix_brew_event_ref_user_id_operation_id")
            .HasDatabaseName("ix_brew_event_ref_user_id_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "StepId" },
                "ix_brew_event_ref_user_id_brew_session_id_step_id"
            )
            .HasDatabaseName("ix_brew_event_ref_user_id_brew_session_id_step_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "UsageId" },
                "ix_brew_event_ref_user_id_brew_session_id_usage_id"
            )
            .HasDatabaseName("ix_brew_event_ref_user_id_brew_session_id_usage_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId", "MeasurementId" },
                "ix_brew_event_ref_user_id_brew_session_id_measurement_id"
            )
            .HasDatabaseName("ix_brew_event_ref_user_id_brew_session_id_measurement_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_event_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_event_user_id_brew_session_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_event_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionStepRow>(x => x.BrewSessionStep)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId", "BrewSessionId", "StepId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_event_user_id_brew_session_id_step_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewIngredientUsageRow>(x => x.BrewIngredientUsage)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId", "BrewSessionId", "UsageId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_event_user_id_brew_session_id_usage_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewMeasurementRow>(x => x.BrewMeasurement)
            .WithMany(x => x.BrewEventItems)
            .HasForeignKey("UserId", "BrewSessionId", "MeasurementId")
            .HasPrincipalKey("UserId", "BrewSessionId", "Id")
            .HasConstraintName("fk_brew_event_user_id_brew_session_id_measurement_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
