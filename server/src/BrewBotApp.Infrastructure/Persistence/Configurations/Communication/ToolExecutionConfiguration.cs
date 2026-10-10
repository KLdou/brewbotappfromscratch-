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

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class ToolExecutionRowConfiguration : IEntityTypeConfiguration<ToolExecutionRow>
{
    public void Configure(EntityTypeBuilder<ToolExecutionRow> builder)
    {
        builder.ToTable(
            "tool_execution",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_tool_execution_value_tool_name",
                    "btrim(tool_name) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_tool_execution_value_status",
                    "status IN ('Started', 'Succeeded', 'Failed')"
                );
                table.HasCheckConstraint(
                    "ck_tool_execution_value_error_code",
                    "btrim(error_code) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_tool_execution_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_tool_execution");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.ConversationId)
            .HasColumnName("conversation_id")
            .HasColumnOrder(2)
            .IsRequired(false);
        builder
            .Property(x => x.MessageId)
            .HasColumnName("message_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.OperationId)
            .HasColumnName("operation_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder.Property(x => x.ToolName).HasColumnName("tool_name").HasColumnOrder(5).IsRequired();
        builder
            .Property(x => x.Arguments)
            .HasColumnName("arguments")
            .HasColumnOrder(6)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.Result)
            .HasColumnName("result")
            .HasColumnOrder(7)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnOrder(8)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.StartedAt)
            .HasColumnName("started_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ErrorCode)
            .HasColumnName("error_code")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(13)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(15)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_tool_execution_owner")
            .IsUnique()
            .HasDatabaseName("uq_tool_execution_owner");
        builder
            .HasIndex(new[] { "ExpiresAt", "Id" }, "ix_tool_execution_retention")
            .HasDatabaseName("ix_tool_execution_retention");
        builder
            .HasIndex(
                new[] { "UserId", "ConversationId" },
                "ix_tool_execution_ref_user_id_conversation_id"
            )
            .HasDatabaseName("ix_tool_execution_ref_user_id_conversation_id");
        builder
            .HasIndex(new[] { "UserId", "MessageId" }, "ix_tool_execution_ref_user_id_message_id")
            .HasDatabaseName("ix_tool_execution_ref_user_id_message_id");
        builder
            .HasIndex(
                new[] { "UserId", "OperationId" },
                "ix_tool_execution_ref_user_id_operation_id"
            )
            .HasDatabaseName("ix_tool_execution_ref_user_id_operation_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ToolExecutionItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_tool_execution_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationRow>(x => x.Conversation)
            .WithMany(x => x.ToolExecutionItems)
            .HasForeignKey("UserId", "ConversationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_tool_execution_user_id_conversation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationMessageRow>(x => x.ConversationMessage)
            .WithMany(x => x.ToolExecutionItems)
            .HasForeignKey("UserId", "MessageId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_tool_execution_user_id_message_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<DomainOperationRow>(x => x.DomainOperation)
            .WithMany(x => x.ToolExecutionItems)
            .HasForeignKey("UserId", "OperationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_tool_execution_user_id_operation_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
