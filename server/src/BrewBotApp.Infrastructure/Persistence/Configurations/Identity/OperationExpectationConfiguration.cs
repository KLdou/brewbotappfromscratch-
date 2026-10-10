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

public sealed class OperationExpectationRowConfiguration
    : IEntityTypeConfiguration<OperationExpectationRow>
{
    public void Configure(EntityTypeBuilder<OperationExpectationRow> builder)
    {
        builder.ToTable(
            "operation_expectation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_operation_expectation_value_entity_kind",
                    "btrim(entity_kind) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_operation_expectation_value_expected_version",
                    "expected_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_operation_expectation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.EntityKind)
            .HasColumnName("entity_kind")
            .HasColumnOrder(3)
            .IsRequired();
        builder.Property(x => x.EntityId).HasColumnName("entity_id").HasColumnOrder(4).IsRequired();
        builder
            .Property(x => x.ExpectedVersion)
            .HasColumnName("expected_version")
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
            .HasIndex(x => new { x.UserId, x.Id }, "uq_operation_expectation_owner")
            .IsUnique()
            .HasDatabaseName("uq_operation_expectation_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.OperationId,
                    x.EntityKind,
                    x.EntityId,
                },
                "uq_operation_expectation_target"
            )
            .IsUnique()
            .HasDatabaseName("uq_operation_expectation_target");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.OperationExpectationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_operation_expectation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.OperationExpectationItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_expectation_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
