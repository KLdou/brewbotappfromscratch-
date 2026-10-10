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

public sealed class WaterProfileRowConfiguration : IEntityTypeConfiguration<WaterProfileRow>
{
    public void Configure(EntityTypeBuilder<WaterProfileRow> builder)
    {
        builder.ToTable(
            "water_profile",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_water_profile_value_name", "btrim(name) <> ''");
                table.HasCheckConstraint(
                    "ck_water_profile_value_ca_ppm",
                    "ca_ppm <> 'NaN'::numeric AND ca_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_mg_ppm",
                    "mg_ppm <> 'NaN'::numeric AND mg_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_na_ppm",
                    "na_ppm <> 'NaN'::numeric AND na_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_cl_ppm",
                    "cl_ppm <> 'NaN'::numeric AND cl_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_so4_ppm",
                    "so4_ppm <> 'NaN'::numeric AND so4_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_hco3_ppm",
                    "hco3_ppm <> 'NaN'::numeric AND hco3_ppm >= 0"
                );
                table.HasCheckConstraint(
                    "ck_water_profile_value_ph",
                    "ph <> 'NaN'::numeric AND ph >= 0 AND ph <= 14"
                );
                table.HasCheckConstraint("ck_water_profile_value_notes", "btrim(notes) <> ''");
                table.HasCheckConstraint(
                    "ck_water_profile_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_water_profile");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.CaPpm)
            .HasColumnName("ca_ppm")
            .HasColumnOrder(3)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.MgPpm)
            .HasColumnName("mg_ppm")
            .HasColumnOrder(4)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.NaPpm)
            .HasColumnName("na_ppm")
            .HasColumnOrder(5)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ClPpm)
            .HasColumnName("cl_ppm")
            .HasColumnOrder(6)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.So4Ppm)
            .HasColumnName("so4_ppm")
            .HasColumnOrder(7)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.Hco3Ppm)
            .HasColumnName("hco3_ppm")
            .HasColumnOrder(8)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.Ph)
            .HasColumnName("ph")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.SourceDocumentVersionId)
            .HasColumnName("source_document_version_id")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnOrder(11).IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(14)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_water_profile_owner");
        builder
            .HasIndex(
                new[] { "SourceDocumentVersionId" },
                "ix_water_profile_ref_source_document_version_id"
            )
            .HasDatabaseName("ix_water_profile_ref_source_document_version_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.WaterProfileItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_water_profile_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.WaterProfileItems)
            .HasForeignKey("SourceDocumentVersionId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_water_profile_source_document_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
