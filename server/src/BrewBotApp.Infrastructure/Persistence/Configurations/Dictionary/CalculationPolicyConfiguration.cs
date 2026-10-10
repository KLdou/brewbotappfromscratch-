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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Dictionary;

public sealed class CalculationPolicyRowConfiguration
    : IEntityTypeConfiguration<CalculationPolicyRow>
{
    public void Configure(EntityTypeBuilder<CalculationPolicyRow> builder)
    {
        builder.ToTable(
            "calculation_policy",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_calculation_policy_value_key", "btrim(key) <> ''");
                table.HasCheckConstraint(
                    "ck_calculation_policy_value_revision_number",
                    "revision_number >= 1"
                );
                table.HasCheckConstraint(
                    "ck_calculation_policy_value_initial_efficiency_percent",
                    "initial_efficiency_percent <> 'NaN'::numeric AND initial_efficiency_percent >= 0 AND initial_efficiency_percent <= 100"
                );
                table.HasCheckConstraint(
                    "ck_calculation_policy_value_efficiency_basis",
                    "efficiency_basis IN ('MashExtraction', 'IntoFermenter')"
                );
                table.HasCheckConstraint(
                    "ck_calculation_policy_value_malt_absorption_ml_per_g",
                    "malt_absorption_ml_per_g <> 'NaN'::numeric AND malt_absorption_ml_per_g >= 0"
                );
                table.HasCheckConstraint(
                    "ck_calculation_policy_value_description",
                    "btrim(description) <> ''"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_calculation_policy");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.Key).HasColumnName("key").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.RevisionNumber)
            .HasColumnName("revision_number")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.InitialEfficiencyPercent)
            .HasColumnName("initial_efficiency_percent")
            .HasColumnOrder(3)
            .HasPrecision(18, 6)
            .IsRequired();
        builder
            .Property(x => x.EfficiencyBasis)
            .HasColumnName("efficiency_basis")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.MaltAbsorptionMlPerG)
            .HasColumnName("malt_absorption_ml_per_g")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceDocumentVersionId)
            .HasColumnName("source_document_version_id")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(7)
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.Key, x.RevisionNumber }, "uq_calculation_policy_revision")
            .IsUnique()
            .HasDatabaseName("uq_calculation_policy_revision");
        builder
            .HasIndex(
                new[] { "SourceDocumentVersionId" },
                "ix_calculation_policy_ref_source_document_version_id"
            )
            .HasDatabaseName("ix_calculation_policy_ref_source_document_version_id");
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.CalculationPolicyItems)
            .HasForeignKey("SourceDocumentVersionId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_calculation_policy_source_document_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
