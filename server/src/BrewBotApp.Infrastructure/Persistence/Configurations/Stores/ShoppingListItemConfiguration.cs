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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Stores;

public sealed class ShoppingListItemRowConfiguration : IEntityTypeConfiguration<ShoppingListItemRow>
{
    public void Configure(EntityTypeBuilder<ShoppingListItemRow> builder)
    {
        builder.ToTable(
            "shopping_list_item",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_original_name",
                    "btrim(original_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_required_amount",
                    "required_amount <> 'NaN'::numeric AND required_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_required_unit",
                    "required_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_planned_package_count",
                    "planned_package_count >= 1"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_grain_state",
                    "grain_state IN ('Whole', 'Milled')"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_status",
                    "status IN ('Planned', 'Purchased', 'Unavailable', 'Skipped')"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_selected_package_amount",
                    "selected_package_amount <> 'NaN'::numeric AND selected_package_amount >= 0"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_selected_package_unit",
                    "selected_package_unit IN ('g', 'ml', 'each')"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_selected_package_price",
                    "selected_package_price <> 'NaN'::numeric AND selected_package_price >= 0"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_selected_currency",
                    "selected_currency ~ '^[A-Z]{3}$'"
                );
                table.HasCheckConstraint("ck_shopping_list_item_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_shopping_list_item_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_required_count",
                    "required_unit <> 'each' OR required_amount = trunc(required_amount)"
                );
                table.HasCheckConstraint(
                    "ck_shopping_list_item_positive_quantity",
                    "required_amount > 0"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_shopping_list_item");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.ShoppingListId)
            .HasColumnName("shopping_list_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.CanonicalIngredientId)
            .HasColumnName("canonical_ingredient_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.OriginalName)
            .HasColumnName("original_name")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.RequiredAmount)
            .HasColumnName("required_amount")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.RequiredUnit)
            .HasColumnName("required_unit")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.StoreOfferId)
            .HasColumnName("store_offer_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.PlannedPackageCount)
            .HasColumnName("planned_package_count")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.GrainState)
            .HasColumnName("grain_state")
            .HasColumnOrder(9)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.SelectedPackageAmount)
            .HasColumnName("selected_package_amount")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SelectedPackageUnit)
            .HasColumnName("selected_package_unit")
            .HasColumnOrder(12)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.SelectedPackagePrice)
            .HasColumnName("selected_package_price")
            .HasColumnOrder(13)
            .HasPrecision(18, 4)
            .IsRequired(false);
        builder
            .Property(x => x.SelectedCurrency)
            .HasColumnName("selected_currency")
            .HasColumnOrder(14)
            .HasColumnType("character(3)")
            .HasMaxLength(3)
            .IsRequired(false);
        builder
            .Property(x => x.PurchasedAt)
            .HasColumnName("purchased_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(16).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(17)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(18)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(19)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_shopping_list_item_owner");
        builder
            .HasIndex(
                new[] { "UserId", "ShoppingListId" },
                "ix_shopping_list_item_ref_user_id_shopping_list_id"
            )
            .HasDatabaseName("ix_shopping_list_item_ref_user_id_shopping_list_id");
        builder
            .HasIndex(
                new[] { "CanonicalIngredientId" },
                "ix_shopping_list_item_ref_canonical_ingredient_id"
            )
            .HasDatabaseName("ix_shopping_list_item_ref_canonical_ingredient_id");
        builder
            .HasIndex(new[] { "StoreOfferId" }, "ix_shopping_list_item_ref_store_offer_id")
            .HasDatabaseName("ix_shopping_list_item_ref_store_offer_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ShoppingListItemItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_shopping_list_item_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ShoppingListRow>(x => x.ShoppingList)
            .WithMany(x => x.ShoppingListItemItems)
            .HasForeignKey("UserId", "ShoppingListId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_shopping_list_item_user_id_shopping_list_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CanonicalIngredientRow>(x => x.CanonicalIngredient)
            .WithMany(x => x.ShoppingListItemItems)
            .HasForeignKey("CanonicalIngredientId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_shopping_list_item_canonical_ingredient_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<StoreOfferRow>(x => x.StoreOffer)
            .WithMany(x => x.ShoppingListItemItems)
            .HasForeignKey("StoreOfferId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_shopping_list_item_store_offer_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
