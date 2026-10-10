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

public sealed class RecipeVersionRowConfiguration : IEntityTypeConfiguration<RecipeVersionRow>
{
    public void Configure(EntityTypeBuilder<RecipeVersionRow> builder)
    {
        builder.ToTable(
            "recipe_version",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_recipe_version_value_revision_number",
                    "revision_number >= 1"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_name_snapshot",
                    "btrim(name_snapshot) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_volume_ml",
                    "target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_volume_basis",
                    "target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_og_brix",
                    "target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_fg_brix",
                    "target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_abv_percent",
                    "target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_ibu",
                    "target_ibu <> 'NaN'::numeric AND target_ibu >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_target_color_ebc",
                    "target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_efficiency_percent",
                    "efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_efficiency_basis",
                    "efficiency_basis IN ('MashExtraction', 'IntoFermenter')"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_source_kind",
                    "btrim(source_kind) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_source_url",
                    "btrim(source_url) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_source_name",
                    "btrim(source_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_source_author",
                    "btrim(source_author) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_value_source_format",
                    "btrim(source_format) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_volume_basis",
                    "(target_volume_ml IS NULL) = (target_volume_basis IS NULL)"
                );
                table.HasCheckConstraint(
                    "ck_recipe_version_efficiency_basis",
                    "(efficiency_percent IS NULL) = (efficiency_basis IS NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_recipe_version");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.RecipeId).HasColumnName("recipe_id").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.RevisionNumber)
            .HasColumnName("revision_number")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.ParentVersionId)
            .HasColumnName("parent_version_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.NameSnapshot)
            .HasColumnName("name_snapshot")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.BeerStyleId)
            .HasColumnName("beer_style_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetVolumeMl)
            .HasColumnName("target_volume_ml")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetVolumeBasis)
            .HasColumnName("target_volume_basis")
            .HasColumnOrder(8)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.TargetOgBrix)
            .HasColumnName("target_og_brix")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetFgBrix)
            .HasColumnName("target_fg_brix")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetAbvPercent)
            .HasColumnName("target_abv_percent")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetIbu)
            .HasColumnName("target_ibu")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetColorEbc)
            .HasColumnName("target_color_ebc")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EfficiencyPercent)
            .HasColumnName("efficiency_percent")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.EfficiencyBasis)
            .HasColumnName("efficiency_basis")
            .HasColumnOrder(15)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.CalculationPolicyId)
            .HasColumnName("calculation_policy_id")
            .HasColumnOrder(16)
            .IsRequired(false);
        builder
            .Property(x => x.SourceKind)
            .HasColumnName("source_kind")
            .HasColumnOrder(17)
            .IsRequired();
        builder
            .Property(x => x.SourceUrl)
            .HasColumnName("source_url")
            .HasColumnOrder(18)
            .IsRequired(false);
        builder
            .Property(x => x.SourceName)
            .HasColumnName("source_name")
            .HasColumnOrder(19)
            .IsRequired(false);
        builder
            .Property(x => x.SourceAuthor)
            .HasColumnName("source_author")
            .HasColumnOrder(20)
            .IsRequired(false);
        builder
            .Property(x => x.SourceFormat)
            .HasColumnName("source_format")
            .HasColumnOrder(21)
            .IsRequired(false);
        builder
            .Property(x => x.SourceRaw)
            .HasColumnName("source_raw")
            .HasColumnOrder(22)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.ProposalOperationId)
            .HasColumnName("proposal_operation_id")
            .HasColumnOrder(23)
            .IsRequired();
        builder
            .Property(x => x.AcceptedAt)
            .HasColumnName("accepted_at")
            .HasColumnOrder(24)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(25)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_recipe_version_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.RecipeId,
                    x.RevisionNumber,
                },
                "uq_recipe_version_revision"
            )
            .IsUnique()
            .HasDatabaseName("uq_recipe_version_revision");
        builder
            .HasAlternateKey(x => new
            {
                x.UserId,
                x.RecipeId,
                x.Id,
            })
            .HasName("uq_recipe_version_anchor_user_id_recipe_id_id");
        builder
            .HasIndex(new[] { "BeerStyleId" }, "ix_recipe_version_ref_beer_style_id")
            .HasDatabaseName("ix_recipe_version_ref_beer_style_id");
        builder
            .HasIndex(
                new[] { "CalculationPolicyId" },
                "ix_recipe_version_ref_calculation_policy_id"
            )
            .HasDatabaseName("ix_recipe_version_ref_calculation_policy_id");
        builder
            .HasIndex(
                new[] { "UserId", "ProposalOperationId" },
                "ix_recipe_version_ref_user_id_proposal_operation_id"
            )
            .HasDatabaseName("ix_recipe_version_ref_user_id_proposal_operation_id");
        builder
            .HasIndex(
                new[] { "UserId", "RecipeId", "ParentVersionId" },
                "ix_recipe_version_ref_user_id_recipe_id_parent_version_id"
            )
            .HasDatabaseName("ix_recipe_version_ref_user_id_recipe_id_parent_version_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_version_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeRow>(x => x.Recipe)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("UserId", "RecipeId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_recipe_version_user_id_recipe_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BeerStyleRow>(x => x.BeerStyle)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("BeerStyleId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_version_beer_style_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<CalculationPolicyRow>(x => x.CalculationPolicy)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("CalculationPolicyId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_recipe_version_calculation_policy_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("UserId", "ProposalOperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_recipe_version_user_id_proposal_operation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.RecipeVersionItems)
            .HasForeignKey("UserId", "RecipeId", "ParentVersionId")
            .HasPrincipalKey("UserId", "RecipeId", "Id")
            .HasConstraintName("fk_recipe_version_user_id_recipe_id_parent_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
