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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Identity;

public sealed class DomainOperationRowConfiguration : IEntityTypeConfiguration<DomainOperationRow>
{
    public void Configure(EntityTypeBuilder<DomainOperationRow> builder)
    {
        builder.ToTable(
            "domain_operation",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_domain_operation_value_kind", "btrim(kind) <> ''");
                table.HasCheckConstraint(
                    "ck_domain_operation_value_idempotency_key",
                    "btrim(idempotency_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_request_hash",
                    "request_hash ~ '^[0-9a-f]{64}$'"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_status",
                    "status IN ('Prepared', 'AwaitingConfirmation', 'Committed', 'Rejected', 'Expired')"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_confirmed_preview_hash",
                    "confirmed_preview_hash ~ '^[0-9a-f]{64}$'"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_confirmation_callback_digest",
                    "octet_length(confirmation_callback_digest) = 32"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_error_code",
                    "btrim(error_code) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_pending_expiry",
                    "status <> 'AwaitingConfirmation' OR expires_at IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_commit_time",
                    "(status = 'Committed') = (committed_at IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "ck_domain_operation_confirmation_evidence",
                    "(confirmed_at IS NULL AND confirmed_preview_hash IS NULL AND confirmation_source_message_id IS NULL AND confirmation_callback_digest IS NULL) OR (confirmed_at IS NOT NULL AND confirmed_preview_hash IS NOT NULL AND num_nonnulls(confirmation_source_message_id, confirmation_callback_digest) = 1)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_domain_operation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasColumnOrder(3)
            .IsRequired();
        builder
            .Property(x => x.RequestHash)
            .HasColumnName("request_hash")
            .HasColumnOrder(4)
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired();
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.SourceMessageId)
            .HasColumnName("source_message_id")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.TargetPlanId)
            .HasColumnName("target_plan_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.TargetSessionId)
            .HasColumnName("target_session_id")
            .HasColumnOrder(8)
            .IsRequired(false);
        builder
            .Property(x => x.CandidateRecipeVersionId)
            .HasColumnName("candidate_recipe_version_id")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.CandidateMeasurementRevisionId)
            .HasColumnName("candidate_measurement_revision_id")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.CandidateUsageRevisionId)
            .HasColumnName("candidate_usage_revision_id")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CommittedAt)
            .HasColumnName("committed_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ConfirmedPreviewHash)
            .HasColumnName("confirmed_preview_hash")
            .HasColumnOrder(14)
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired(false);
        builder
            .Property(x => x.ConfirmedAt)
            .HasColumnName("confirmed_at")
            .HasColumnOrder(15)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ConfirmationSourceMessageId)
            .HasColumnName("confirmation_source_message_id")
            .HasColumnOrder(16)
            .IsRequired(false);
        builder
            .Property(x => x.ConfirmationCallbackDigest)
            .HasColumnName("confirmation_callback_digest")
            .HasColumnOrder(17)
            .HasColumnType("bytea")
            .IsRequired(false);
        builder
            .Property(x => x.ErrorCode)
            .HasColumnName("error_code")
            .HasColumnOrder(18)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(19)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(20)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(21)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_domain_operation_owner");
        builder
            .HasIndex(x => new { x.UserId, x.IdempotencyKey }, "uq_domain_operation_idempotency")
            .IsUnique()
            .HasDatabaseName("uq_domain_operation_idempotency");
        builder
            .HasIndex(new[] { "UserId", "ExpiresAt", "Id" }, "ix_domain_operation_pending")
            .HasDatabaseName("ix_domain_operation_pending")
            .HasFilter("status = 'AwaitingConfirmation'");
        builder
            .HasIndex(
                new[] { "UserId", "SourceMessageId" },
                "ix_domain_operation_ref_user_id_source_message_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_source_message_id");
        builder
            .HasIndex(
                new[] { "UserId", "ConfirmationSourceMessageId" },
                "ix_domain_operation_ref_user_id_confirmation_source_message_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_confirmation_source_message_id");
        builder
            .HasIndex(
                new[] { "UserId", "TargetPlanId" },
                "ix_domain_operation_ref_user_id_target_plan_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_target_plan_id");
        builder
            .HasIndex(
                new[] { "UserId", "TargetSessionId" },
                "ix_domain_operation_ref_user_id_target_session_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_target_session_id");
        builder
            .HasIndex(
                new[] { "UserId", "CandidateRecipeVersionId" },
                "ix_domain_operation_ref_user_id_candidate_recipe_version_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_candidate_recipe_version_id");
        builder
            .HasIndex(
                new[] { "UserId", "CandidateMeasurementRevisionId" },
                "ix_domain_operation_ref_user_id_candidate_measurem_51ad7b468ba9"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_candidate_measurem_51ad7b468ba9");
        builder
            .HasIndex(
                new[] { "UserId", "CandidateUsageRevisionId" },
                "ix_domain_operation_ref_user_id_candidate_usage_revision_id"
            )
            .HasDatabaseName("ix_domain_operation_ref_user_id_candidate_usage_revision_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_domain_operation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationMessageRow>(x => x.ConversationMessageByUserIdSourceMessageId)
            .WithMany(x => x.DomainOperationByUserIdSourceMessageIdItems)
            .HasForeignKey("UserId", "SourceMessageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_source_message_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationMessageRow>(x =>
                x.ConversationMessageByUserIdConfirmationSourceMessageId
            )
            .WithMany(x => x.DomainOperationByUserIdConfirmationSourceMessageIdItems)
            .HasForeignKey("UserId", "ConfirmationSourceMessageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_confirmation_source_message_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId", "TargetPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_target_plan_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId", "TargetSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_target_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<RecipeVersionRow>(x => x.RecipeVersion)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId", "CandidateRecipeVersionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_candidate_recipe_version_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementRevisionRow>(x => x.MeasurementRevision)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId", "CandidateMeasurementRevisionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_candidate_measurement_revision_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewUsageRevisionRow>(x => x.BrewUsageRevision)
            .WithMany(x => x.DomainOperationItems)
            .HasForeignKey("UserId", "CandidateUsageRevisionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_domain_operation_user_id_candidate_usage_revision_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
