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

public sealed class AnswerSourceRowConfiguration : IEntityTypeConfiguration<AnswerSourceRow>
{
    public void Configure(EntityTypeBuilder<AnswerSourceRow> builder)
    {
        builder.ToTable(
            "answer_source",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_answer_source_value_position", "position >= 0");
                table.HasCheckConstraint(
                    "ck_answer_source_value_kind",
                    "kind IN ('Markdown', 'Rag', 'ModelGeneral')"
                );
                table.HasCheckConstraint("ck_answer_source_value_locator", "btrim(locator) <> ''");
                table.HasCheckConstraint(
                    "ck_answer_source_value_claim_label",
                    "btrim(claim_label) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_answer_source_value_retrieval_score",
                    "retrieval_score <> 'NaN'::numeric"
                );
                table.HasCheckConstraint(
                    "ck_answer_source_source",
                    "(kind = 'ModelGeneral' AND document_version_id IS NULL AND chunk_id IS NULL) OR (kind = 'Markdown' AND document_version_id IS NOT NULL AND chunk_id IS NULL) OR (kind = 'Rag' AND document_version_id IS NOT NULL AND chunk_id IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_answer_source");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.MessageId)
            .HasColumnName("message_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder.Property(x => x.Position).HasColumnName("position").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.DocumentVersionId)
            .HasColumnName("document_version_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.ChunkId)
            .HasColumnName("chunk_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.Locator)
            .HasColumnName("locator")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.ClaimLabel)
            .HasColumnName("claim_label")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.RetrievalScore)
            .HasColumnName("retrieval_score")
            .HasColumnOrder(9)
            .HasPrecision(18, 6)
            .IsRequired(false);
        builder
            .Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_answer_source_owner")
            .IsUnique()
            .HasDatabaseName("uq_answer_source_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.UserId,
                    x.MessageId,
                    x.Position,
                },
                "uq_answer_source_position"
            )
            .IsUnique()
            .HasDatabaseName("uq_answer_source_position");
        builder
            .HasIndex(new[] { "ExpiresAt", "Id" }, "ix_answer_source_retention")
            .HasDatabaseName("ix_answer_source_retention");
        builder
            .HasIndex(new[] { "DocumentVersionId" }, "ix_answer_source_ref_document_version_id")
            .HasDatabaseName("ix_answer_source_ref_document_version_id");
        builder
            .HasIndex(
                new[] { "DocumentVersionId", "ChunkId" },
                "ix_answer_source_ref_document_version_id_chunk_id"
            )
            .HasDatabaseName("ix_answer_source_ref_document_version_id_chunk_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.AnswerSourceItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_answer_source_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationMessageRow>(x => x.ConversationMessage)
            .WithMany(x => x.AnswerSourceItems)
            .HasForeignKey("UserId", "MessageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_answer_source_user_id_message_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<KnowledgeDocumentVersionRow>(x => x.KnowledgeDocumentVersion)
            .WithMany(x => x.AnswerSourceItems)
            .HasForeignKey("DocumentVersionId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_answer_source_document_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<KnowledgeChunkRow>(x => x.KnowledgeChunk)
            .WithMany(x => x.AnswerSourceItems)
            .HasForeignKey("DocumentVersionId", "ChunkId")
            .HasPrincipalKey("DocumentVersionId", "Id")
            .HasConstraintName("fk_answer_source_document_version_id_chunk_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
