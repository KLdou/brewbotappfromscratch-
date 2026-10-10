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

public sealed class DomainAuditRowConfiguration : IEntityTypeConfiguration<DomainAuditRow>
{
    public void Configure(EntityTypeBuilder<DomainAuditRow> builder)
    {
        builder.ToTable(
            "domain_audit",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_domain_audit_value_entity_kind",
                    "btrim(entity_kind) <> ''"
                );
                table.HasCheckConstraint("ck_domain_audit_value_action", "btrim(action) <> ''");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_domain_audit");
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
        builder.Property(x => x.Action).HasColumnName("action").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.Details)
            .HasColumnName("details")
            .HasColumnOrder(6)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_domain_audit_owner")
            .IsUnique()
            .HasDatabaseName("uq_domain_audit_owner");
        builder
            .HasIndex(
                new[] { "UserId", "EntityKind", "EntityId", "CreatedAt", "Id" },
                "ix_domain_audit_entity"
            )
            .HasDatabaseName("ix_domain_audit_entity");
        builder
            .HasIndex(new[] { "UserId", "OperationId" }, "ix_domain_audit_ref_user_id_operation_id")
            .HasDatabaseName("ix_domain_audit_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.DomainAuditItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_domain_audit_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.DomainAuditItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_audit_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
