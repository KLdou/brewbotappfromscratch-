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

public sealed class KnowledgeChunkRowConfiguration : IEntityTypeConfiguration<KnowledgeChunkRow>
{
    public void Configure(EntityTypeBuilder<KnowledgeChunkRow> builder)
    {
        builder.ToTable(
            "knowledge_chunk",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_knowledge_chunk_value_position", "position >= 0");
                table.HasCheckConstraint("ck_knowledge_chunk_value_text", "btrim(text) <> ''");
                table.HasCheckConstraint(
                    "ck_knowledge_chunk_value_locator",
                    "btrim(locator) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_chunk_value_content_hash",
                    "content_hash ~ '^[0-9a-f]{64}$'"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_knowledge_chunk");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder
            .Property(x => x.DocumentVersionId)
            .HasColumnName("document_version_id")
            .HasColumnOrder(1)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(2).IsRequired();
        builder.Property(x => x.Text).HasColumnName("text").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.Locator)
            .HasColumnName("locator")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.ContentHash)
            .HasColumnName("content_hash")
            .HasColumnOrder(5)
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired();
        builder
            .Property(x => x.SearchText)
            .HasColumnName("search_text")
            .HasColumnOrder(6)
            .HasColumnType("tsvector")
            .IsRequired()
            .HasComputedColumnSql("to_tsvector('simple'::regconfig, text)", stored: true);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.DocumentVersionId, x.Position }, "uq_knowledge_chunk_position")
            .IsUnique()
            .HasDatabaseName("uq_knowledge_chunk_position");
        builder
            .HasAlternateKey(x => new { x.DocumentVersionId, x.Id })
            .HasName("uq_knowledge_chunk_anchor_document_version_id_id");
        builder
            .HasIndex(new[] { "SearchText" }, "ix_knowledge_chunk_search")
            .HasDatabaseName("ix_knowledge_chunk_search")
            .HasMethod("gin");
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.KnowledgeChunkItems)
            .HasForeignKey("DocumentVersionId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_knowledge_chunk_document_version_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
