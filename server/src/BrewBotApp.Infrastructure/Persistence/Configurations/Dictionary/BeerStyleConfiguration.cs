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

public sealed class BeerStyleRowConfiguration : IEntityTypeConfiguration<BeerStyleRow>
{
    public void Configure(EntityTypeBuilder<BeerStyleRow> builder)
    {
        builder.ToTable(
            "beer_style",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_beer_style_value_standard", "btrim(standard) <> ''");
                table.HasCheckConstraint(
                    "ck_beer_style_value_standard_version",
                    "btrim(standard_version) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_dataset_revision",
                    "btrim(dataset_revision) <> ''"
                );
                table.HasCheckConstraint("ck_beer_style_value_code", "btrim(code) <> ''");
                table.HasCheckConstraint("ck_beer_style_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_beer_style_value_description",
                    "btrim(description) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_og_brix_min",
                    "og_brix_min <> 'NaN'::numeric AND og_brix_min >= 0 AND og_brix_min <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_og_brix_max",
                    "og_brix_max <> 'NaN'::numeric AND og_brix_max >= 0 AND og_brix_max <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_fg_brix_min",
                    "fg_brix_min <> 'NaN'::numeric AND fg_brix_min <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_fg_brix_max",
                    "fg_brix_max <> 'NaN'::numeric AND fg_brix_max <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_abv_percent_min",
                    "abv_percent_min <> 'NaN'::numeric AND abv_percent_min >= 0 AND abv_percent_min <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_abv_percent_max",
                    "abv_percent_max <> 'NaN'::numeric AND abv_percent_max >= 0 AND abv_percent_max <= 100"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_ibu_min",
                    "ibu_min <> 'NaN'::numeric AND ibu_min >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_ibu_max",
                    "ibu_max <> 'NaN'::numeric AND ibu_max >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_color_ebc_min",
                    "color_ebc_min <> 'NaN'::numeric AND color_ebc_min >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_color_ebc_max",
                    "color_ebc_max <> 'NaN'::numeric AND color_ebc_max >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_ca_min_ppm",
                    "ca_min_ppm <> 'NaN'::numeric AND ca_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_ca_max_ppm",
                    "ca_max_ppm <> 'NaN'::numeric AND ca_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_mg_min_ppm",
                    "mg_min_ppm <> 'NaN'::numeric AND mg_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_mg_max_ppm",
                    "mg_max_ppm <> 'NaN'::numeric AND mg_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_na_min_ppm",
                    "na_min_ppm <> 'NaN'::numeric AND na_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_na_max_ppm",
                    "na_max_ppm <> 'NaN'::numeric AND na_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_cl_min_ppm",
                    "cl_min_ppm <> 'NaN'::numeric AND cl_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_cl_max_ppm",
                    "cl_max_ppm <> 'NaN'::numeric AND cl_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_so4_min_ppm",
                    "so4_min_ppm <> 'NaN'::numeric AND so4_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_so4_max_ppm",
                    "so4_max_ppm <> 'NaN'::numeric AND so4_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_hco3_min_ppm",
                    "hco3_min_ppm <> 'NaN'::numeric AND hco3_min_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_hco3_max_ppm",
                    "hco3_max_ppm <> 'NaN'::numeric AND hco3_max_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_value_chloride_sulfate_preference",
                    "chloride_sulfate_preference IN ('Malt', 'Balanced', 'Hop')"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_og_brix_min_range",
                    "og_brix_min IS NULL OR og_brix_max IS NULL OR og_brix_min <= og_brix_max"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_fg_brix_min_range",
                    "fg_brix_min IS NULL OR fg_brix_max IS NULL OR fg_brix_min <= fg_brix_max"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_abv_percent_min_range",
                    "abv_percent_min IS NULL OR abv_percent_max IS NULL OR abv_percent_min <= abv_percent_max"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_ibu_min_range",
                    "ibu_min IS NULL OR ibu_max IS NULL OR ibu_min <= ibu_max"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_color_ebc_min_range",
                    "color_ebc_min IS NULL OR color_ebc_max IS NULL OR color_ebc_min <= color_ebc_max"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_ca_min_ppm_range",
                    "ca_min_ppm IS NULL OR ca_max_ppm IS NULL OR ca_min_ppm <= ca_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_mg_min_ppm_range",
                    "mg_min_ppm IS NULL OR mg_max_ppm IS NULL OR mg_min_ppm <= mg_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_na_min_ppm_range",
                    "na_min_ppm IS NULL OR na_max_ppm IS NULL OR na_min_ppm <= na_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_cl_min_ppm_range",
                    "cl_min_ppm IS NULL OR cl_max_ppm IS NULL OR cl_min_ppm <= cl_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_so4_min_ppm_range",
                    "so4_min_ppm IS NULL OR so4_max_ppm IS NULL OR so4_min_ppm <= so4_max_ppm"
                );
                table.HasCheckConstraint(
                    "ck_beer_style_hco3_min_ppm_range",
                    "hco3_min_ppm IS NULL OR hco3_max_ppm IS NULL OR hco3_min_ppm <= hco3_max_ppm"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_beer_style");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.Standard).HasColumnName("standard").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.StandardVersion)
            .HasColumnName("standard_version")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.DatasetRevision)
            .HasColumnName("dataset_revision")
            .HasColumnOrder(3)
            .IsRequired();
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(4).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.OgBrixMin)
            .HasColumnName("og_brix_min")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.OgBrixMax)
            .HasColumnName("og_brix_max")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.FgBrixMin)
            .HasColumnName("fg_brix_min")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.FgBrixMax)
            .HasColumnName("fg_brix_max")
            .HasColumnOrder(10)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.AbvPercentMin)
            .HasColumnName("abv_percent_min")
            .HasColumnOrder(11)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.AbvPercentMax)
            .HasColumnName("abv_percent_max")
            .HasColumnOrder(12)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.IbuMin)
            .HasColumnName("ibu_min")
            .HasColumnOrder(13)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.IbuMax)
            .HasColumnName("ibu_max")
            .HasColumnOrder(14)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbcMin)
            .HasColumnName("color_ebc_min")
            .HasColumnOrder(15)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ColorEbcMax)
            .HasColumnName("color_ebc_max")
            .HasColumnOrder(16)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.CaMinPpm)
            .HasColumnName("ca_min_ppm")
            .HasColumnOrder(17)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.CaMaxPpm)
            .HasColumnName("ca_max_ppm")
            .HasColumnOrder(18)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.MgMinPpm)
            .HasColumnName("mg_min_ppm")
            .HasColumnOrder(19)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.MgMaxPpm)
            .HasColumnName("mg_max_ppm")
            .HasColumnOrder(20)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.NaMinPpm)
            .HasColumnName("na_min_ppm")
            .HasColumnOrder(21)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.NaMaxPpm)
            .HasColumnName("na_max_ppm")
            .HasColumnOrder(22)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ClMinPpm)
            .HasColumnName("cl_min_ppm")
            .HasColumnOrder(23)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ClMaxPpm)
            .HasColumnName("cl_max_ppm")
            .HasColumnOrder(24)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.So4MinPpm)
            .HasColumnName("so4_min_ppm")
            .HasColumnOrder(25)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.So4MaxPpm)
            .HasColumnName("so4_max_ppm")
            .HasColumnOrder(26)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.Hco3MinPpm)
            .HasColumnName("hco3_min_ppm")
            .HasColumnOrder(27)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.Hco3MaxPpm)
            .HasColumnName("hco3_max_ppm")
            .HasColumnOrder(28)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ChlorideSulfatePreference)
            .HasColumnName("chloride_sulfate_preference")
            .HasColumnOrder(29)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.SourceDocumentVersionId)
            .HasColumnName("source_document_version_id")
            .HasColumnOrder(30)
            .IsRequired(false);
        builder
            .Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnOrder(31)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(32)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(
                x => new
                {
                    x.Standard,
                    x.StandardVersion,
                    x.DatasetRevision,
                    x.Code,
                },
                "uq_beer_style_standard_code"
            )
            .IsUnique()
            .HasDatabaseName("uq_beer_style_standard_code");
        builder
            .HasIndex(
                new[] { "SourceDocumentVersionId" },
                "ix_beer_style_ref_source_document_version_id"
            )
            .HasDatabaseName("ix_beer_style_ref_source_document_version_id");
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.BeerStyleItems)
            .HasForeignKey("SourceDocumentVersionId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_beer_style_source_document_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
