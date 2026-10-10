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

public sealed class InventoryTransactionRowConfiguration
    : IEntityTypeConfiguration<InventoryTransactionRow>
{
    public void Configure(EntityTypeBuilder<InventoryTransactionRow> builder)
    {
        builder.ToTable(
            "inventory_transaction",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_transaction_value_line_number",
                    "line_number >= 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_transaction_value_kind",
                    "kind IN ('Receipt', 'Purchase', 'BrewUsage', 'ManualAdjustment', 'Waste', 'Correction', 'Return', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_transaction_value_amount_delta",
                    "amount_delta <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_inventory_transaction_value_reason",
                    "btrim(reason) <> ''"
                );
                table.HasCheckConstraint("ck_inventory_transaction_nonzero", "amount_delta <> 0");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_inventory_transaction");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.LineNumber)
            .HasColumnName("line_number")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.AmountDelta)
            .HasColumnName("amount_delta")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.CorrectionOfId)
            .HasColumnName("correction_of_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.OccurredAt)
            .HasColumnName("occurred_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.Property(x => x.Reason).HasColumnName("reason").HasColumnOrder(9).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_inventory_transaction_owner")
            .IsUnique()
            .HasDatabaseName("uq_inventory_transaction_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.OperationId,
                    x.LineNumber,
                },
                "uq_inventory_transaction_operation_line"
            )
            .IsUnique()
            .HasDatabaseName("uq_inventory_transaction_operation_line");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.InventoryItemId,
                x.Id,
            })
            .HasName("uq_inventory_transaction_anchor_user_id_inventory_item_id_id");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "CreatedAt", "Id" },
                "ix_inventory_transaction_history"
            )
            .HasDatabaseName("ix_inventory_transaction_history")
            .IsDescending(false, false, true, false);
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "CorrectionOfId" },
                "ix_inventory_transaction_ref_user_id_inventory_ite_6a8e7e40f0c5"
            )
            .HasDatabaseName("ix_inventory_transaction_ref_user_id_inventory_ite_6a8e7e40f0c5");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryTransactionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_transaction_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.InventoryTransactionItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_transaction_user_id_inventory_item_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.InventoryTransactionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_inventory_transaction_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryTransactionRow>(x => x.InventoryTransaction)
            .WithMany(x => x.InventoryTransactionItems)
            .HasForeignKey("UserId", "InventoryItemId", "CorrectionOfId")
            .HasPrincipalKey("UserId", "InventoryItemId", "Id")
            .HasConstraintName("fk_inventory_transaction_user_id_inventory_item_id_d11e0dfda39b")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
