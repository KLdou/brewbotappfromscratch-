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

public sealed class UsageLedgerAllocationRowConfiguration
    : IEntityTypeConfiguration<UsageLedgerAllocationRow>
{
    public void Configure(EntityTypeBuilder<UsageLedgerAllocationRow> builder)
    {
        builder.ToTable(
            "usage_ledger_allocation",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_usage_ledger_allocation_value_line_number",
                    "line_number >= 0"
                );
                table.HasCheckConstraint(
                    "ck_usage_ledger_allocation_value_consumed_delta",
                    "consumed_delta <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_usage_ledger_allocation_value_kind",
                    "kind IN ('StockEffect', 'Associate', 'ReverseAssociation')"
                );
                table.HasCheckConstraint(
                    "ck_usage_ledger_allocation_nonzero",
                    "consumed_delta <> 0"
                );
                table.HasCheckConstraint(
                    "ck_usage_ledger_allocation_reversal",
                    "(kind = 'ReverseAssociation') = (reverses_id IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_usage_ledger_allocation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.UsageId).HasColumnName("usage_id").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.TransactionId)
            .HasColumnName("transaction_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.LineNumber)
            .HasColumnName("line_number")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.ConsumedDelta)
            .HasColumnName("consumed_delta")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(8)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.ReversesId)
            .HasColumnName("reverses_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_usage_ledger_allocation_owner")
            .IsUnique()
            .HasDatabaseName("uq_usage_ledger_allocation_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.OperationId,
                    x.LineNumber,
                },
                "uq_usage_ledger_allocation_operation_line"
            )
            .IsUnique()
            .HasDatabaseName("uq_usage_ledger_allocation_operation_line");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.InventoryItemId,
                x.Id,
            })
            .HasName("uq_usage_ledger_allocation_anchor_user_id_inventory_item_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "UsageId" },
                "ix_usage_ledger_allocation_ref_user_id_inventory_i_7bd855a1e5b1"
            )
            .HasDatabaseName("ix_usage_ledger_allocation_ref_user_id_inventory_i_7bd855a1e5b1");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "TransactionId" },
                "ix_usage_ledger_allocation_ref_user_id_inventory_i_2ed2897db46b"
            )
            .HasDatabaseName("ix_usage_ledger_allocation_ref_user_id_inventory_i_2ed2897db46b");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "ReversesId" },
                "ix_usage_ledger_allocation_ref_user_id_inventory_i_f24d01c5338a"
            )
            .HasDatabaseName("ix_usage_ledger_allocation_ref_user_id_inventory_i_f24d01c5338a");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.UsageLedgerAllocationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_usage_ledger_allocation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.UsageLedgerAllocationItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_usage_ledger_allocation_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewIngredientUsageRow>(x => x.BrewIngredientUsage)
            .WithMany(x => x.UsageLedgerAllocationItems)
            .HasForeignKey("UserId", "UsageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryTransactionRow>(x => x.InventoryTransaction)
            .WithMany(x => x.UsageLedgerAllocationItems)
            .HasForeignKey("UserId", "InventoryItemId", "TransactionId")
            .HasPrincipalKey("UserId", "InventoryItemId", "Id")
            .HasConstraintName("fk_usage_ledger_allocation_user_id_inventory_item__d7681684108f")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<UsageLedgerAllocationRow>(x => x.UsageLedgerAllocation)
            .WithMany(x => x.UsageLedgerAllocationItems)
            .HasForeignKey("UserId", "InventoryItemId", "ReversesId")
            .HasPrincipalKey("UserId", "InventoryItemId", "Id")
            .HasConstraintName("fk_usage_ledger_allocation_user_id_inventory_item__8a225a3d3452")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
