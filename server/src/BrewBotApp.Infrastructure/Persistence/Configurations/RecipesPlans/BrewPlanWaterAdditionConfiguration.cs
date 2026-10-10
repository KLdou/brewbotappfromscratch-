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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.RecipesPlans;

public sealed class BrewPlanWaterAdditionRowConfiguration
    : IEntityTypeConfiguration<BrewPlanWaterAdditionRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanWaterAdditionRow> builder)
    {
        builder.ToTable("brew_plan_water_addition", "brew", table => { });
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_water_addition");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.WaterGroupId)
            .HasColumnName("water_group_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.IngredientId)
            .HasColumnName("ingredient_id")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(5)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.PlanRevisionId)
            .HasColumnName("plan_revision_id")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_water_addition_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_water_addition_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewPlanId,
                    x.PlanRevisionId,
                    x.IngredientId,
                },
                "uq_brew_plan_water_addition_ingredient"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_water_addition_ingredient");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "PlanRevisionId", "WaterGroupId" },
                "ix_brew_plan_water_addition_ref_user_id_brew_plan__df63f9296ebd"
            )
            .HasDatabaseName("ix_brew_plan_water_addition_ref_user_id_brew_plan__df63f9296ebd");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanWaterAdditionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_water_addition_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRevisionRow>(x => x.BrewPlanRevision)
            .WithMany(x => x.BrewPlanWaterAdditionItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId")
            .HasPrincipalKey("UserId", "BrewPlanId", "Id")
            .HasConstraintName("fk_brew_plan_water_addition_user_id_brew_plan_id_p_56f639919c91")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanWaterRow>(x => x.BrewPlanWater)
            .WithMany(x => x.BrewPlanWaterAdditionItems)
            .HasForeignKey("UserId", "BrewPlanId", "PlanRevisionId", "WaterGroupId")
            .HasPrincipalKey("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_plan_water_addition_user_id_brew_plan_id_p_27900523c768")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanIngredientRow>(x => x.BrewPlanIngredient)
            .WithOne(x => x.BrewPlanWaterAdditionItem)
            .HasForeignKey<BrewPlanWaterAdditionRow>(
                "UserId",
                "BrewPlanId",
                "PlanRevisionId",
                "IngredientId"
            )
            .HasPrincipalKey<BrewPlanIngredientRow>("UserId", "BrewPlanId", "PlanRevisionId", "Id")
            .HasConstraintName("fk_brew_plan_water_addition_user_id_brew_plan_id_p_230e9729c2d6")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
