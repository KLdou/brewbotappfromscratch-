using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class InventoryReceiptJournalMappingTests
{
    [Fact]
    public void Inventory_receipt_journal_maps_exact_columns_keys_checks_fk_and_indexes()
    {
        var model = BuildDesignModel();
        var journal = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew" && entity.GetTableName() == "inventory_receipt_journal"
        );
        var store = StoreObjectIdentifier.Table("inventory_receipt_journal", "brew");

        Assert.DoesNotContain(journal.GetProperties(), property => property.IsShadowProperty());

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
            ("bot_key", 2, "text", false, null, false),
            ("chat_key", 3, "text", false, null, false),
            ("thread_key", 4, "text", true, null, false),
            ("primary_update_id", 5, "bigint", false, null, false),
            ("telegram_message_id", 6, "bigint", false, null, false),
            ("correlation_id", 7, "uuid", false, null, false),
            ("arguments_json", 8, "jsonb", false, null, false),
            ("idempotency_key", 9, "text", false, null, false),
            ("execution_state", 10, "character varying(40)", false, null, false),
            ("delivery_state", 11, "character varying(40)", false, null, false),
            ("lease_until", 12, "timestamp with time zone", true, null, false),
            ("receipt_result_json", 13, "jsonb", true, null, false),
            ("command_error_json", 14, "jsonb", true, null, false),
            ("delivery_failure_code", 15, "character varying(40)", true, null, false),
            ("created_at", 16, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("updated_at", 17, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("concurrency_version", 18, "bigint", false, "1", true),
        };

        Assert.Equal(expectedColumns.Length, journal.GetProperties().Count());
        foreach (var expected in expectedColumns)
        {
            var property = Assert.Single(
                journal.GetProperties(),
                candidate => candidate.GetColumnName(store) == expected.ColumnName
            );
            Assert.Equal(expected.Order, property.GetColumnOrder(store));
            Assert.Equal(expected.StoreType, property.GetColumnType(), ignoreCase: true);
            Assert.Equal(expected.Nullable, property.IsNullable);
            Assert.Equal(expected.DefaultSql, property.GetDefaultValueSql());
            Assert.Equal(expected.IsConcurrencyToken, property.IsConcurrencyToken);
        }

        var pk = journal.FindPrimaryKey();
        Assert.NotNull(pk);
        Assert.Equal("pk_inventory_receipt_journal", pk.GetName());
        Assert.Equal(["id"], pk.Properties.Select(property => property.GetColumnName(store)));

        var alternateKeys = journal
            .GetKeys()
            .Where(key => !key.IsPrimaryKey())
            .ToDictionary(key => key.GetName()!, key => key);
        Assert.Equal(2, alternateKeys.Count);
        Assert.Equal(
            ["bot_key", "id"],
            alternateKeys["uq_inventory_receipt_journal_bot_id"]
                .Properties.Select(property => property.GetColumnName(store))
        );
        Assert.Equal(
            ["user_id", "id"],
            alternateKeys["uq_inventory_receipt_journal_owner"]
                .Properties.Select(property => property.GetColumnName(store))
        );

        var indexes = journal
            .GetIndexes()
            .ToDictionary(index => index.GetDatabaseName()!, index => index);
        Assert.Equal(3, indexes.Count);
        AssertUniqueIndex(
            indexes["uq_inventory_receipt_journal_bot_chat_message"],
            store,
            ["bot_key", "chat_key", "telegram_message_id"]
        );
        AssertUniqueIndex(
            indexes["uq_inventory_receipt_journal_idempotency_key"],
            store,
            ["idempotency_key"]
        );
        AssertUniqueIndex(
            indexes["uq_inventory_receipt_journal_bot_primary_update"],
            store,
            ["bot_key", "primary_update_id"]
        );

        var fk = Assert.Single(journal.GetForeignKeys());
        Assert.Equal("fk_inventory_receipt_journal_user_id", fk.GetConstraintName());
        Assert.Equal("app_user", fk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(["user_id"], fk.Properties.Select(property => property.GetColumnName(store)));

        var checks = journal
            .GetCheckConstraints()
            .ToDictionary(constraint => constraint.Name!, constraint => constraint.Sql!);
        Assert.Equal(18, checks.Count);
        Assert.Contains("IS TRUE", checks["ck_inventory_receipt_journal_state_matrix"]);
        Assert.Contains("IS TRUE", checks["ck_inventory_receipt_journal_value_arguments_json"]);
        Assert.Contains(
            "IS TRUE",
            checks["ck_inventory_receipt_journal_value_receipt_result_json"]
        );
        Assert.Contains("IS TRUE", checks["ck_inventory_receipt_journal_value_command_error_json"]);
        Assert.Contains(
            "octet_length(idempotency_key)",
            checks["ck_inventory_receipt_journal_value_idempotency_key"]
        );
        Assert.Contains(
            "'delivery_failed'",
            checks["ck_inventory_receipt_journal_value_delivery_failure_code"]
        );
        Assert.Contains(
            "'delivery_exception'",
            checks["ck_inventory_receipt_journal_value_delivery_failure_code"]
        );
    }

    [Fact]
    public void Inventory_receipt_journal_update_maps_composite_pk_same_bot_fk_and_index()
    {
        var model = BuildDesignModel();
        var update = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew"
                && entity.GetTableName() == "inventory_receipt_journal_update"
        );
        var store = StoreObjectIdentifier.Table("inventory_receipt_journal_update", "brew");

        Assert.DoesNotContain(update.GetProperties(), property => property.IsShadowProperty());

        var expectedColumns = new (
            string ColumnName,
            int Order,
            string StoreType,
            bool Nullable,
            string? DefaultSql
        )[]
        {
            ("bot_key", 0, "text", false, null),
            ("update_id", 1, "bigint", false, null),
            ("journal_id", 2, "uuid", false, null),
            ("created_at", 3, "timestamp with time zone", false, "CURRENT_TIMESTAMP"),
        };

        Assert.Equal(expectedColumns.Length, update.GetProperties().Count());
        foreach (var expected in expectedColumns)
        {
            var property = Assert.Single(
                update.GetProperties(),
                candidate => candidate.GetColumnName(store) == expected.ColumnName
            );
            Assert.Equal(expected.Order, property.GetColumnOrder(store));
            Assert.Equal(expected.StoreType, property.GetColumnType(), ignoreCase: true);
            Assert.Equal(expected.Nullable, property.IsNullable);
            Assert.Equal(expected.DefaultSql, property.GetDefaultValueSql());
        }

        var pk = update.FindPrimaryKey();
        Assert.NotNull(pk);
        Assert.Equal("pk_inventory_receipt_journal_update", pk.GetName());
        Assert.Equal(
            ["bot_key", "update_id"],
            pk.Properties.Select(property => property.GetColumnName(store))
        );

        var fk = Assert.Single(update.GetForeignKeys());
        Assert.Equal("fk_inventory_receipt_journal_update_journal", fk.GetConstraintName());
        Assert.Equal("inventory_receipt_journal", fk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(
            ["bot_key", "journal_id"],
            fk.Properties.Select(property => property.GetColumnName(store))
        );
        var journalStore = StoreObjectIdentifier.Table("inventory_receipt_journal", "brew");
        Assert.Equal(
            ["bot_key", "id"],
            fk.PrincipalKey.Properties.Select(property => property.GetColumnName(journalStore))
        );

        var index = Assert.Single(update.GetIndexes());
        Assert.Equal("ix_inventory_receipt_journal_update_journal", index.GetDatabaseName());
        Assert.False(index.IsUnique);
        Assert.Equal(
            ["bot_key", "journal_id"],
            index.Properties.Select(property => property.GetColumnName(store))
        );

        var checks = update
            .GetCheckConstraints()
            .ToDictionary(constraint => constraint.Name!, constraint => constraint.Sql!);
        Assert.Equal(3, checks.Count);
        Assert.Contains(
            "btrim(bot_key)",
            checks["ck_inventory_receipt_journal_update_value_bot_key"]
        );
        Assert.Equal(
            "update_id > 0",
            checks["ck_inventory_receipt_journal_update_value_update_id"]
        );
        Assert.Equal(
            "journal_id <> '00000000-0000-0000-0000-000000000000'::uuid",
            checks["ck_inventory_receipt_journal_update_value_journal_id"]
        );
    }

    private static void AssertUniqueIndex(
        IIndex index,
        StoreObjectIdentifier store,
        string[] expectedColumns
    )
    {
        Assert.True(index.IsUnique);
        Assert.Null(index.GetFilter());
        Assert.Equal(
            expectedColumns,
            index.Properties.Select(property => property.GetColumnName(store))
        );
    }

    private static IModel BuildDesignModel()
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        return context.GetService<IDesignTimeModel>().Model;
    }
}
