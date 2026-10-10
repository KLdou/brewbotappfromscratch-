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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.EquipmentWater;

public sealed class EquipmentPowerRowConfiguration : IEntityTypeConfiguration<EquipmentPowerRow>
{
    public void Configure(EntityTypeBuilder<EquipmentPowerRow> builder)
    {
        builder.ToTable(
            "equipment_power",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_equipment_power_value_watts", "watts >= 1");
                table.HasCheckConstraint(
                    "ck_equipment_power_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_equipment_power");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.EquipmentId)
            .HasColumnName("equipment_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder.Property(x => x.Watts).HasColumnName("watts").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(4)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(6)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_equipment_power_owner")
            .IsUnique()
            .HasDatabaseName("uq_equipment_power_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.EquipmentId,
                    x.Watts,
                },
                "uq_equipment_power_watts"
            )
            .IsUnique()
            .HasDatabaseName("uq_equipment_power_watts");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.EquipmentId,
                x.Id,
            })
            .HasName("uq_equipment_power_anchor_user_id_equipment_id_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.EquipmentPowerItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_equipment_power_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<EquipmentRow>(x => x.Equipment)
            .WithMany(x => x.EquipmentPowerItems)
            .HasForeignKey("UserId", "EquipmentId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_equipment_power_user_id_equipment_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
