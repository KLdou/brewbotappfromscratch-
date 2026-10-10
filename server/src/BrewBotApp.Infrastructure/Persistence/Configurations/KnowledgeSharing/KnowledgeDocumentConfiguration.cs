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

public sealed class KnowledgeDocumentRowConfiguration
    : IEntityTypeConfiguration<KnowledgeDocumentRow>
{
    public void Configure(EntityTypeBuilder<KnowledgeDocumentRow> builder)
    {
        builder.ToTable(
            "knowledge_document",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_knowledge_document_value_key", "btrim(key) <> ''");
                table.HasCheckConstraint("ck_knowledge_document_value_title", "btrim(title) <> ''");
                table.HasCheckConstraint(
                    "ck_knowledge_document_value_kind",
                    "kind IN ('MarkdownGuide', 'Book', 'Article', 'Manufacturer', 'Other')"
                );
                table.HasCheckConstraint(
                    "ck_knowledge_document_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_knowledge_document");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.Key).HasColumnName("key").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(3)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.CurrentVersionId)
            .HasColumnName("current_version_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnOrder(5)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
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
            .HasIndex(x => x.Key, "uq_knowledge_document_key")
            .IsUnique()
            .HasDatabaseName("uq_knowledge_document_key");
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.KnowledgeDocumentItems)
            .HasForeignKey("Id", "CurrentVersionId")
            .HasPrincipalKey("DocumentId", "Id")
            .HasConstraintName("fk_knowledge_document_id_current_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
