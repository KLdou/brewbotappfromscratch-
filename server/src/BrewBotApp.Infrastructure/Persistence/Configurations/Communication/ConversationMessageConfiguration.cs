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

public sealed class ConversationMessageRowConfiguration
    : IEntityTypeConfiguration<ConversationMessageRow>
{
    public void Configure(EntityTypeBuilder<ConversationMessageRow> builder)
    {
        builder.ToTable(
            "conversation_message",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_conversation_message_value_role",
                    "role IN ('User', 'Assistant', 'System', 'Tool')"
                );
                table.HasCheckConstraint(
                    "ck_conversation_message_value_kind",
                    "kind IN ('Text', 'VoiceTranscript', 'ToolResult')"
                );
                table.HasCheckConstraint("ck_conversation_message_value_text", "btrim(text) <> ''");
                table.HasCheckConstraint(
                    "ck_conversation_message_value_raw_transcript",
                    "btrim(raw_transcript) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_conversation_message_value_bot_key",
                    "btrim(bot_key) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_conversation_message_telegram_tuple",
                    "num_nonnulls(bot_key, chat_id, telegram_message_id) IN (0, 3)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_conversation_message");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.ConversationId)
            .HasColumnName("conversation_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder
            .Property(x => x.InboxId)
            .HasColumnName("inbox_id")
            .HasColumnOrder(3)
            .IsRequired(false);
        builder
            .Property(x => x.Role)
            .HasColumnName("role")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.Kind)
            .HasColumnName("kind")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired();
        builder.Property(x => x.Text).HasColumnName("text").HasColumnOrder(6).IsRequired();
        builder
            .Property(x => x.RawTranscript)
            .HasColumnName("raw_transcript")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.RawTranscriptExpiresAt)
            .HasColumnName("raw_transcript_expires_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.BotKey)
            .HasColumnName("bot_key")
            .HasColumnOrder(9)
            .IsRequired(false);
        builder
            .Property(x => x.ChatId)
            .HasColumnName("chat_id")
            .HasColumnOrder(10)
            .IsRequired(false);
        builder
            .Property(x => x.TelegramMessageId)
            .HasColumnName("telegram_message_id")
            .HasColumnOrder(11)
            .IsRequired(false);
        builder
            .Property(x => x.BrewPlanId)
            .HasColumnName("brew_plan_id")
            .HasColumnOrder(12)
            .IsRequired(false);
        builder
            .Property(x => x.BrewSessionId)
            .HasColumnName("brew_session_id")
            .HasColumnOrder(13)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(14)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .HasAlternateKey(x => new { x.UserId, x.Id })
            .HasName("uq_conversation_message_owner");
        builder
            .HasIndex(
                new[] { "BotKey", "ChatId", "TelegramMessageId" },
                "ix_conversation_message_incoming_message"
            )
            .HasDatabaseName("ix_conversation_message_incoming_message")
            .IsUnique()
            .HasFilter("role = 'User' AND telegram_message_id IS NOT NULL");
        builder
            .HasIndex(new[] { "InboxId" }, "ix_conversation_message_inbox")
            .HasDatabaseName("ix_conversation_message_inbox")
            .IsUnique()
            .HasFilter("inbox_id IS NOT NULL");
        builder
            .HasIndex(
                new[] { "UserId", "ConversationId", "CreatedAt", "Id" },
                "ix_conversation_message_context"
            )
            .HasDatabaseName("ix_conversation_message_context")
            .IsDescending(false, false, true, false);
        builder
            .HasIndex(new[] { "InboxId" }, "ix_conversation_message_ref_inbox_id")
            .HasDatabaseName("ix_conversation_message_ref_inbox_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewPlanId" },
                "ix_conversation_message_ref_user_id_brew_plan_id"
            )
            .HasDatabaseName("ix_conversation_message_ref_user_id_brew_plan_id");
        builder
            .HasIndex(
                new[] { "UserId", "BrewSessionId" },
                "ix_conversation_message_ref_user_id_brew_session_id"
            )
            .HasDatabaseName("ix_conversation_message_ref_user_id_brew_session_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ConversationMessageItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_conversation_message_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ConversationRow>(x => x.Conversation)
            .WithMany(x => x.ConversationMessageItems)
            .HasForeignKey("UserId", "ConversationId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_message_user_id_conversation_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<TelegramInboxRow>(x => x.TelegramInbox)
            .WithMany(x => x.ConversationMessageItems)
            .HasForeignKey("InboxId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_conversation_message_inbox_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.ConversationMessageItems)
            .HasForeignKey("UserId", "BrewPlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_message_user_id_brew_plan_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.ConversationMessageItems)
            .HasForeignKey("UserId", "BrewSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_message_user_id_brew_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
