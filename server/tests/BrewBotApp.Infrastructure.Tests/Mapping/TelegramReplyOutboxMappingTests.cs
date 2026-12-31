using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class TelegramReplyOutboxMappingTests
{
    private const string expectedPlainTextCheckSql =
        "btrim(plain_text) <> '' AND char_length(plain_text) <= 4096";

    private const string expectedStatusCheckSql =
        "status IN ('Pending', 'Claimed', 'Sent', 'Suppressed')";

    private const string expectedAttemptsCheckSql = "attempts >= 0";

    private const string expectedConcurrencyVersionCheckSql = "concurrency_version >= 1";

    private const string expectedTimestampsCheckSql = "updated_at >= created_at";

    private const string expectedAttemptsByStatusCheckSql = "status = 'Pending' OR attempts >= 1";

    private const string expectedLeaseStateCheckSql =
        "(status = 'Claimed' AND lease_token IS NOT NULL AND lease_token <> '00000000-0000-0000-0000-000000000000'::uuid AND lease_until IS NOT NULL AND lease_until > updated_at) OR (status <> 'Claimed' AND lease_token IS NULL AND lease_until IS NULL)";

    private const string expectedSentMessageIdCheckSql =
        "(status = 'Sent' AND sent_telegram_message_id IS NOT NULL AND sent_telegram_message_id > 0) OR (status <> 'Sent' AND sent_telegram_message_id IS NULL)";

    [Fact]
    public void Telegram_reply_outbox_maps_exact_owned_mutable_columns_keys_checks_fks_and_work_index()
    {
        var model = BuildDesignModel();
        var outbox = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew" && entity.GetTableName() == "telegram_reply_outbox"
        );
        var store = StoreObjectIdentifier.Table("telegram_reply_outbox", "brew");

        Assert.DoesNotContain(outbox.GetProperties(), property => property.IsShadowProperty());

        var expectedColumns = new (
            string ColumnName,
            int Order,
            string StoreType,
            bool Nullable,
            string? DefaultSql,
            bool IsConcurrencyToken
        )[]
        {
            ("id", 0, "uuid", false, null, false),
            ("user_id", 1, "uuid", false, null, false),
            ("message_id", 2, "uuid", false, null, false),
            ("plain_text", 3, "text", false, null, false),
            ("status", 4, "character varying(40)", false, null, false),
            ("attempts", 5, "integer", false, "0", false),
            ("lease_token", 6, "uuid", true, null, false),
            ("lease_until", 7, "timestamp with time zone", true, null, false),
            ("sent_telegram_message_id", 8, "bigint", true, null, false),
            ("created_at", 9, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("updated_at", 10, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("concurrency_version", 11, "bigint", false, "1", true),
            ("receipt_journal_id", 12, "uuid", true, null, false),
        };

        Assert.Equal(expectedColumns.Length, outbox.GetProperties().Count());
        foreach (var expected in expectedColumns)
        {
            var property = Assert.Single(
                outbox.GetProperties(),
                candidate => candidate.GetColumnName(store) == expected.ColumnName
            );
            Assert.Equal(expected.Order, property.GetColumnOrder(store));
            Assert.Equal(expected.StoreType, property.GetColumnType(), ignoreCase: true);
            Assert.Equal(expected.Nullable, property.IsNullable);
            Assert.Equal(expected.DefaultSql, property.GetDefaultValueSql());
            Assert.Equal(expected.IsConcurrencyToken, property.IsConcurrencyToken);
        }

        var pk = outbox.FindPrimaryKey();
        Assert.NotNull(pk);
        Assert.Equal("pk_telegram_reply_outbox", pk.GetName());
        Assert.Equal(["id"], pk.Properties.Select(property => property.GetColumnName(store)));

        var checks = outbox
            .GetCheckConstraints()
            .ToDictionary(constraint => constraint.Name!, constraint => constraint.Sql!);
        Assert.Equal(8, checks.Count);
        Assert.Equal(
            expectedPlainTextCheckSql,
            checks["ck_telegram_reply_outbox_value_plain_text"]
        );
        Assert.Equal(expectedStatusCheckSql, checks["ck_telegram_reply_outbox_value_status"]);
        Assert.Equal(expectedAttemptsCheckSql, checks["ck_telegram_reply_outbox_value_attempts"]);
        Assert.Equal(
            expectedConcurrencyVersionCheckSql,
            checks["ck_telegram_reply_outbox_value_concurrency_version"]
        );
        Assert.Equal(expectedTimestampsCheckSql, checks["ck_telegram_reply_outbox_timestamps"]);
        Assert.Equal(
            expectedAttemptsByStatusCheckSql,
            checks["ck_telegram_reply_outbox_attempts_by_status"]
        );
        Assert.Equal(expectedLeaseStateCheckSql, checks["ck_telegram_reply_outbox_lease_state"]);
        Assert.Equal(
            expectedSentMessageIdCheckSql,
            checks["ck_telegram_reply_outbox_sent_message_id"]
        );

        var indexes = outbox
            .GetIndexes()
            .ToDictionary(index => index.GetDatabaseName()!, index => index);
        Assert.Equal(5, indexes.Count);

        var ownerUnique = indexes["uq_telegram_reply_outbox_owner"];
        Assert.True(ownerUnique.IsUnique);
        Assert.Null(ownerUnique.GetFilter());
        Assert.Equal(
            ["user_id", "id"],
            ownerUnique.Properties.Select(property => property.GetColumnName(store))
        );

        var messageUnique = indexes["uq_telegram_reply_outbox_message"];
        Assert.True(messageUnique.IsUnique);
        Assert.Null(messageUnique.GetFilter());
        Assert.Equal(
            ["message_id"],
            messageUnique.Properties.Select(property => property.GetColumnName(store))
        );

        var workIndex = indexes["ix_telegram_reply_outbox_work"];
        Assert.False(workIndex.IsUnique);
        Assert.Null(workIndex.GetFilter());
        Assert.Equal(
            ["status", "lease_until", "created_at", "id"],
            workIndex.Properties.Select(property => property.GetColumnName(store))
        );

        var receiptUniqueIndex = indexes["ix_telegram_reply_outbox_receipt_journal"];
        Assert.True(receiptUniqueIndex.IsUnique);
        Assert.Equal("receipt_journal_id IS NOT NULL", receiptUniqueIndex.GetFilter());
        Assert.Equal(
            ["receipt_journal_id"],
            receiptUniqueIndex.Properties.Select(property => property.GetColumnName(store))
        );

        var receiptFkIndex = indexes["ix_telegram_reply_outbox_ref_user_id_receipt_journal_id"];
        Assert.False(receiptFkIndex.IsUnique);
        Assert.Null(receiptFkIndex.GetFilter());
        Assert.Equal(
            ["user_id", "receipt_journal_id"],
            receiptFkIndex.Properties.Select(property => property.GetColumnName(store))
        );

        var fks = outbox.GetForeignKeys().ToDictionary(fk => fk.GetConstraintName()!, fk => fk);
        Assert.Equal(3, fks.Count);

        var ownerFk = fks["fk_telegram_reply_outbox_user_id"];
        Assert.Equal("app_user", ownerFk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, ownerFk.DeleteBehavior);
        Assert.True(ownerFk.IsRequired);
        Assert.False(ownerFk.IsUnique);
        Assert.Equal(
            ["user_id"],
            ownerFk.Properties.Select(property => property.GetColumnName(store))
        );
        Assert.Equal(
            ["id"],
            ownerFk.PrincipalKey.Properties.Select(property =>
                property.GetColumnName(StoreObjectIdentifier.Table("app_user", "brew"))
            )
        );
        Assert.Equal("AppUser", ownerFk.DependentToPrincipal?.Name);
        Assert.Equal("TelegramReplyOutboxItems", ownerFk.PrincipalToDependent?.Name);

        var messageFk = fks["fk_telegram_reply_outbox_user_id_message_id"];
        Assert.Equal("conversation_message", messageFk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, messageFk.DeleteBehavior);
        Assert.True(messageFk.IsRequired);
        Assert.False(messageFk.IsUnique);
        Assert.Equal(
            ["user_id", "message_id"],
            messageFk.Properties.Select(property => property.GetColumnName(store))
        );
        Assert.Equal(
            ["user_id", "id"],
            messageFk.PrincipalKey.Properties.Select(property =>
                property.GetColumnName(StoreObjectIdentifier.Table("conversation_message", "brew"))
            )
        );
        Assert.Equal("ConversationMessage", messageFk.DependentToPrincipal?.Name);
        Assert.Equal("TelegramReplyOutboxItems", messageFk.PrincipalToDependent?.Name);

        var receiptFk = fks["fk_telegram_reply_outbox_user_id_receipt_journal_id"];
        Assert.Equal("inventory_receipt_journal", receiptFk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, receiptFk.DeleteBehavior);
        Assert.False(receiptFk.IsRequired);
        Assert.False(receiptFk.IsUnique);
        Assert.Equal(
            ["user_id", "receipt_journal_id"],
            receiptFk.Properties.Select(property => property.GetColumnName(store))
        );
        Assert.Equal(
            ["user_id", "id"],
            receiptFk.PrincipalKey.Properties.Select(property =>
                property.GetColumnName(
                    StoreObjectIdentifier.Table("inventory_receipt_journal", "brew")
                )
            )
        );
        Assert.Equal("InventoryReceiptJournal", receiptFk.DependentToPrincipal?.Name);
        Assert.Equal("TelegramReplyOutboxItems", receiptFk.PrincipalToDependent?.Name);
    }

    private static IModel BuildDesignModel()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
            .Options;

        using var context = new BrewBotDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }
}
