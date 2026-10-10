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

public sealed class PackagingEntryRowConfiguration : IEntityTypeConfiguration<PackagingEntryRow>
{
    public void Configure(EntityTypeBuilder<PackagingEntryRow> builder)
    {
        builder.ToTable(
            "packaging_entry",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_packaging_entry_value_container_kind",
                    "btrim(container_kind) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_packaging_entry_value_filled_count",
                    "filled_count >= 1"
                );
                table.HasCheckConstraint(
                    "ck_packaging_entry_value_nominal_volume_ml",
                    "nominal_volume_ml <> 'NaN'::numeric AND nominal_volume_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_packaging_entry_positive_quantity",
                    "nominal_volume_ml > 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_packaging_entry");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.ContainerKind)
            .HasColumnName("container_kind")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.FilledCount)
            .HasColumnName("filled_count")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.NominalVolumeMl)
            .HasColumnName("nominal_volume_ml")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.PackagedOn)
            .HasColumnName("packaged_on")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(7)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_packaging_entry_owner")
            .IsUnique()
            .HasDatabaseName("uq_packaging_entry_owner");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId" },
                "ix_packaging_entry_ref_user_id_brew_session_id"
            )
            .HasDatabaseName("ix_packaging_entry_ref_user_id_brew_session_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_packaging_entry_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_packaging_entry_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.PackagingEntryItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_packaging_entry_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.PackagingEntryItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_packaging_entry_user_id_brew_session_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.PackagingEntryItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_packaging_entry_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
