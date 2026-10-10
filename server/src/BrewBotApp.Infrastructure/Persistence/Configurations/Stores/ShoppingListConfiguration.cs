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

public sealed class ShoppingListRowConfiguration : IEntityTypeConfiguration<ShoppingListRow>
{
    public void Configure(EntityTypeBuilder<ShoppingListRow> builder)
    {
        builder.ToTable(
            "shopping_list",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_shopping_list_value_status",
                    "status IN ('Draft', 'Open', 'Completed', 'Cancelled')"
                );
                table.HasCheckConstraint("ck_shopping_list_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_shopping_list_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_shopping_list");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CompletedAt)
            .HasColumnName("completed_at")
            .HasColumnOrder(4)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(5).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(6)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(8)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_shopping_list_owner");
        builder
            .HasIndex(new[] { "UserId", "BrewPlanId" }, "ix_shopping_list_ref_user_id_brew_plan_id")
            .HasDatabaseName("ix_shopping_list_ref_user_id_brew_plan_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ShoppingListItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_shopping_list_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.ShoppingListItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_shopping_list_user_id_brew_plan_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
