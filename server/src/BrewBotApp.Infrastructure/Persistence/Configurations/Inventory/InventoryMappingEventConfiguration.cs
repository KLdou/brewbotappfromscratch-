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

public sealed class InventoryMappingEventRowConfiguration
    : IEntityTypeConfiguration<InventoryMappingEventRow>
{
    public void Configure(EntityTypeBuilder<InventoryMappingEventRow> builder)
    {
        builder.ToTable("inventory_mapping_event", "brew", table => { });
        builder.HasKey(x => x.Id).HasName("pk_inventory_mapping_event");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.OldCanonicalId)
            .HasColumnName("old_canonical_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.NewCanonicalId)
            .HasColumnName("new_canonical_id")
            .HasColumnOrder(4)
            .IsRequired(false);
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
            .HasIndex(x => new { x.UserId, x.Id }, "uq_inventory_mapping_event_owner")
            .IsUnique()
            .HasDatabaseName("uq_inventory_mapping_event_owner");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId" },
                "ix_inventory_mapping_event_ref_user_id_inventory_item_id"
            )
            .HasDatabaseName("ix_inventory_mapping_event_ref_user_id_inventory_item_id");
        builder
            .HasIndex(new[] { "OldCanonicalId" }, "ix_inventory_mapping_event_ref_old_canonical_id")
            .HasDatabaseName("ix_inventory_mapping_event_ref_old_canonical_id");
        builder
            .HasIndex(new[] { "NewCanonicalId" }, "ix_inventory_mapping_event_ref_new_canonical_id")
            .HasDatabaseName("ix_inventory_mapping_event_ref_new_canonical_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_inventory_mapping_event_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_inventory_mapping_event_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryMappingEventItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_mapping_event_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.InventoryMappingEventItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_mapping_event_user_id_inventory_item_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredientByOldCanonicalId)
            .WithMany(x => x.InventoryMappingEventByOldCanonicalIdItems)
            .HasForeignKey("OldCanonicalId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_mapping_event_old_canonical_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredientByNewCanonicalId)
            .WithMany(x => x.InventoryMappingEventByNewCanonicalIdItems)
            .HasForeignKey("NewCanonicalId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_mapping_event_new_canonical_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.InventoryMappingEventItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_mapping_event_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
