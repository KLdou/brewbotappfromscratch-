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

public sealed class BrewPlanRevisionRowConfiguration : IEntityTypeConfiguration<BrewPlanRevisionRow>
{
    public void Configure(EntityTypeBuilder<BrewPlanRevisionRow> builder)
    {
        builder.ToTable(
            "brew_plan_revision",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_revision_number",
                    "revision_number >= 1"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_name_snapshot",
                    "btrim(name_snapshot) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_volume_ml",
                    "target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_volume_basis",
                    "target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_og_brix",
                    "target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_fg_brix",
                    "target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_abv_percent",
                    "target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_ibu",
                    "target_ibu <> 'NaN'::numeric AND target_ibu >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_target_color_ebc",
                    "target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_efficiency_percent",
                    "efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_value_efficiency_basis",
                    "efficiency_basis IN ('MashExtraction', 'IntoFermenter')"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_volume_basis",
                    "(target_volume_ml IS NULL) = (target_volume_basis IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_brew_plan_revision_efficiency_basis",
                    "(efficiency_percent IS NULL) = (efficiency_basis IS NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_brew_plan_revision");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.SourceRecipeVersionId)
            .HasColumnName("source_recipe_version_id")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.RevisionNumber)
            .HasColumnName("revision_number")
            .HasColumnOrder(4)
            .IsRequired();
        builder
            .Property(x => x.NameSnapshot)
            .HasColumnName("name_snapshot")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.TargetVolumeMl)
            .HasColumnName("target_volume_ml")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetVolumeBasis)
            .HasColumnName("target_volume_basis")
            .HasColumnOrder(7)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.TargetOgBrix)
            .HasColumnName("target_og_brix")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetFgBrix)
            .HasColumnName("target_fg_brix")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetAbvPercent)
            .HasColumnName("target_abv_percent")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetIbu)
            .HasColumnName("target_ibu")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetColorEbc)
            .HasColumnName("target_color_ebc")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EfficiencyPercent)
            .HasColumnName("efficiency_percent")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EfficiencyBasis)
            .HasColumnName("efficiency_basis")
            .HasColumnOrder(14)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.BeerStyleId)
            .HasColumnName("beer_style_id")
            .HasColumnOrder(15)
            .IsRequired(false);
        builder
            .Property(x => x.CalculationPolicyId)
            .HasColumnName("calculation_policy_id")
            .HasColumnOrder(16)
            .IsRequired(false);
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(17)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(18)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_brew_plan_revision_owner")
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_revision_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.BrewPlanId,
                    x.RevisionNumber,
                },
                "uq_brew_plan_revision_revision"
            )
            .IsUnique()
            .HasDatabaseName("uq_brew_plan_revision_revision");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.Id,
            })
            .HasName("uq_brew_plan_revision_anchor_user_id_brew_plan_id_id");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.BrewPlanId,
                x.Id,
                x.SourceRecipeVersionId,
            })
            .HasName("uq_brew_plan_revision_anchor_user_id_brew_plan_id__415d7aa6d95e");
        builder
            .HasIndex(new[] { "BeerStyleId" }, "ix_brew_plan_revision_ref_beer_style_id")
            .HasDatabaseName("ix_brew_plan_revision_ref_beer_style_id");
        builder
            .HasIndex(
                new[] { "CalculationPolicyId" },
                "ix_brew_plan_revision_ref_calculation_policy_id"
            )
            .HasDatabaseName("ix_brew_plan_revision_ref_calculation_policy_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_brew_plan_revision_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_brew_plan_revision_ref_user_id_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId", "SourceRecipeVersionId" },
                "ix_brew_plan_revision_ref_user_id_brew_plan_id_sou_d0bf51e45611"
            )
            .HasDatabaseName("ix_brew_plan_revision_ref_user_id_brew_plan_id_sou_d0bf51e45611");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.BrewPlanRevisionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_revision_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BeerStyleRow>(x => x.BeerStyle)
            .WithMany(x => x.BrewPlanRevisionItems)
            .HasForeignKey("BeerStyleId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_revision_beer_style_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CalculationPolicyRow>(x => x.CalculationPolicy)
            .WithMany(x => x.BrewPlanRevisionItems)
            .HasForeignKey("CalculationPolicyId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_brew_plan_revision_calculation_policy_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.BrewPlanRevisionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_brew_plan_revision_user_id_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.BrewPlanRevisionItems)
            .HasForeignKey("UserId", "BrewPlanId", "SourceRecipeVersionId")
            .HasPrincipalKey("UserId", "Id", "SourceRecipeVersionId")
            .HasConstraintName("fk_brew_plan_revision_user_id_brew_plan_id_source__5ba23f42e2f8")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
