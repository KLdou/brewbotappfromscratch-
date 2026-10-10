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

public sealed class ConversationRowConfiguration : IEntityTypeConfiguration<ConversationRow>
{
    public void Configure(EntityTypeBuilder<ConversationRow> builder)
    {
        builder.ToTable(
            "conversation",
            "brew",
            table =>
            {
                table.HasCheckConstraint("ck_conversation_value_title", "btrim(title) <> ''");
                table.HasCheckConstraint("ck_conversation_value_summary", "btrim(summary) <> ''");
                table.HasCheckConstraint(
                    "ck_conversation_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_conversation");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder
            .Property(x => x.IdentityId)
            .HasColumnName("identity_id")
            .HasColumnOrder(2)
            .IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasColumnOrder(3).IsRequired(false);
        builder
            .Property(x => x.ActivePlanId)
            .HasColumnName("active_plan_id")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.ActiveSessionId)
            .HasColumnName("active_session_id")
            .HasColumnOrder(5)
            .IsRequired(false);
        builder
            .Property(x => x.Summary)
            .HasColumnName("summary")
            .HasColumnOrder(6)
            .IsRequired(false);
        builder
            .Property(x => x.SummaryAsOf)
            .HasColumnName("summary_as_of")
            .HasColumnOrder(7)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(8)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(9)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(10)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .Property(x => x.ArchivedAt)
            .HasColumnName("archived_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder.HasAlternateKey(x => new { x.UserId, x.Id }).HasName("uq_conversation_owner");
        builder
            .HasIndex(new[] { "UserId", "IdentityId" }, "ix_conversation_ref_user_id_identity_id")
            .HasDatabaseName("ix_conversation_ref_user_id_identity_id");
        builder
            .HasIndex(
                new[] { "UserId", "ActivePlanId" },
                "ix_conversation_ref_user_id_active_plan_id"
            )
            .HasDatabaseName("ix_conversation_ref_user_id_active_plan_id");
        builder
            .HasIndex(
                new[] { "UserId", "ActiveSessionId" },
                "ix_conversation_ref_user_id_active_session_id"
            )
            .HasDatabaseName("ix_conversation_ref_user_id_active_session_id");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.ConversationItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_conversation_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<UserIdentityRow>(x => x.UserIdentity)
            .WithMany(x => x.ConversationItems)
            .HasForeignKey("UserId", "IdentityId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_user_id_identity_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewPlanRow>(x => x.BrewPlan)
            .WithMany(x => x.ConversationItems)
            .HasForeignKey("UserId", "ActivePlanId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_user_id_active_plan_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<BrewSessionRow>(x => x.BrewSession)
            .WithMany(x => x.ConversationItems)
            .HasForeignKey("UserId", "ActiveSessionId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_conversation_user_id_active_session_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
