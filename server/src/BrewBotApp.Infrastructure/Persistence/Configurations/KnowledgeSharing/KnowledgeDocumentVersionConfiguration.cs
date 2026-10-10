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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.KnowledgeSharing;

public sealed class KnowledgeDocumentVersionRowConfiguration
    : IEntityTypeConfiguration<KnowledgeDocumentVersionRow>
{
    public void Configure(EntityTypeBuilder<KnowledgeDocumentVersionRow> builder)
    {
        builder.ToTable(
            "knowledge_document_version",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_edition",
                    "btrim(edition) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_content_hash",
                    "content_hash ~ '^[0-9a-f]{64}$'"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_title",
                    "btrim(title) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_author",
                    "btrim(author) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_url",
                    "btrim(url) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_source_locator",
                    "btrim(source_locator) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_git_revision",
                    "btrim(git_revision) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_value_content_text",
                    "btrim(content_text) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_version_content_location",
                    "content_text IS NOT NULL OR source_locator IS NOT NULL OR url IS NOT NULL"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_knowledge_document_version");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.DocumentId)
            .HasColumnName("document_id")
            .HasColumnOrder(1)
            .IsRequired();
        builder.Property(x => x.Edition).HasColumnName("edition").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.ContentHash)
            .HasColumnName("content_hash")
            .HasColumnOrder(3)
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasColumnOrder(4).IsRequired();
        builder.Property(x => x.Author).HasColumnName("author").HasColumnOrder(5).IsRequired(false);
        builder.Property(x => x.Url).HasColumnName("url").HasColumnOrder(6).IsRequired(false);
        builder
            .Property(x => x.SourceLocator)
            .HasColumnName("source_locator")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.GitRevision)
            .HasColumnName("git_revision")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.ContentText)
            .HasColumnName("content_text")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.VerifiedAt)
            .HasColumnName("verified_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(
                x => new { x.DocumentId, x.ContentHash },
                "uq_knowledge_document_version_content"
            )
            .IsUnique()
            .HasDatabaseName("uq_knowledge_document_version_content");
        builder
            .HasAlternateKey(x => new { x.DocumentId, x.Id })
            .HasName("uq_knowledge_document_version_anchor_document_id_id");
        builder
            .HasOne<KnowledgeDocumentRow>(x => x.KnowledgeDocument)
            .WithMany(x => x.KnowledgeDocumentVersionItems)
            .HasForeignKey("DocumentId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_knowledge_document_version_document_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
