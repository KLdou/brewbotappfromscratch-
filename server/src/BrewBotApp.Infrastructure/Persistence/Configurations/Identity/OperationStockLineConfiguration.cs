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

public sealed class OperationStockLineRowConfiguration
    : IEntityTypeConfiguration<OperationStockLineRow>
{
    public void Configure(EntityTypeBuilder<OperationStockLineRow> builder)
    {
        builder.ToTable(
            "operation_stock_line",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_operation_stock_line_value_position", "position >= 0");
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_amount_delta",
                    "amount_delta <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_requested_actual_amount",
                    "requested_actual_amount <> 'NaN'::numeric AND requested_actual_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_associate_amount",
                    "associate_amount <> 'NaN'::numeric AND associate_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_ingredient_kind",
                    "ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_manufacturer_name",
                    "btrim(manufacturer_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_country_of_origin",
                    "btrim(country_of_origin) <> ''"
                );
                table.HasCheckConstraint("ck_operation_stock_line_value_form", "btrim(form) <> ''");
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_crop_year",
                    "crop_year >= 1900"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_alpha_acid_percent",
                    "alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_color_ebc",
                    "color_ebc <> 'NaN'::numeric AND color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_extract_percent",
                    "extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_extract_basis",
                    "extract_basis IN ('AsIs', 'DryBasis', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_moisture_percent",
                    "moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_concentration_percent",
                    "concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_concentration_basis",
                    "concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_density_g_per_ml",
                    "density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_density_positive",
                    "density_g_per_ml IS NULL OR density_g_per_ml > 0"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_extract_basis",
                    "extract_percent IS NULL OR extract_basis IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_operation_stock_line_concentration_basis",
                    "concentration_percent IS NULL OR concentration_basis IS NOT NULL"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_operation_stock_line");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.InventoryItemId)
            .HasColumnName("inventory_item_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.AmountDelta)
            .HasColumnName("amount_delta")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.ExistingUsageId)
            .HasColumnName("existing_usage_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.RequestedActualAmount)
            .HasColumnName("requested_actual_amount")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExistingTransactionId)
            .HasColumnName("existing_transaction_id")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.AssociateAmount)
            .HasColumnName("associate_amount")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.IngredientKind)
            .HasColumnName("ingredient_kind")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.ManufacturerName)
            .HasColumnName("manufacturer_name")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.CountryOfOrigin)
            .HasColumnName("country_of_origin")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder.Property(x => x.Form).HasColumnName("form").HasColumnOrder(13).IsRequired(false);
        builder
            .Property(x => x.CropYear)
            .HasColumnName("crop_year")
            .HasColumnOrder(14)
            .IsRequired(false);
        builder
            .Property(x => x.AlphaAcidPercent)
            .HasColumnName("alpha_acid_percent")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbc)
            .HasColumnName("color_ebc")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractPercent)
            .HasColumnName("extract_percent")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExtractBasis)
            .HasColumnName("extract_basis")
            .HasColumnOrder(18)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.MoisturePercent)
            .HasColumnName("moisture_percent")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationPercent)
            .HasColumnName("concentration_percent")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ConcentrationBasis)
            .HasColumnName("concentration_basis")
            .HasColumnOrder(21)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.DensityGPerMl)
            .HasColumnName("density_g_per_ml")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.GrainState)
            .HasColumnName("grain_state")
            .HasColumnOrder(23)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(24)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_operation_stock_line_owner")
            .IsUnique()
            .HasDatabaseName("uq_operation_stock_line_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.OperationId,
                    x.Position,
                },
                "uq_operation_stock_line_line"
            )
            .IsUnique()
            .HasDatabaseName("uq_operation_stock_line_line");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId" },
                "ix_operation_stock_line_ref_user_id_inventory_item_id"
            )
            .HasDatabaseName("ix_operation_stock_line_ref_user_id_inventory_item_id");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "ExistingUsageId" },
                "ix_operation_stock_line_ref_user_id_inventory_item_eb5f01fe7934"
            )
            .HasDatabaseName("ix_operation_stock_line_ref_user_id_inventory_item_eb5f01fe7934");
        builder
            .HasIndex(
                new[] { "UserId", "InventoryItemId", "ExistingTransactionId" },
                "ix_operation_stock_line_ref_user_id_inventory_item_743291d5bd01"
            )
            .HasDatabaseName("ix_operation_stock_line_ref_user_id_inventory_item_743291d5bd01");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.OperationStockLineItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_operation_stock_line_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.OperationStockLineItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_stock_line_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryItemRow>(x => x.InventoryItem)
            .WithMany(x => x.OperationStockLineItems)
            .HasForeignKey("UserId", "InventoryItemId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_stock_line_user_id_inventory_item_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewIngredientUsageRow>(x => x.BrewIngredientUsage)
            .WithMany(x => x.OperationStockLineItems)
            .HasForeignKey("UserId", "ExistingUsageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_operation_stock_line_user_id_inventory_item_id__a09514e30104")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<InventoryTransactionRow>(x => x.InventoryTransaction)
            .WithMany(x => x.OperationStockLineItems)
            .HasForeignKey("UserId", "InventoryItemId", "ExistingTransactionId")
            .HasPrincipalKey("UserId", "InventoryItemId", "Id")
            .HasConstraintName("fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
