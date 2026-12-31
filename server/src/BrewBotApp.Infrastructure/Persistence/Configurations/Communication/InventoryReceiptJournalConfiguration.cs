using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Communication;

public sealed class InventoryReceiptJournalRowConfiguration
    : IEntityTypeConfiguration<InventoryReceiptJournalRow>
{
    public const string ArgumentsJsonCheckSql =
        "(jsonb_typeof(arguments_json) = 'object' AND octet_length(arguments_json::text) <= 16384 AND arguments_json ?& ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn'] AND (arguments_json - ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn']) = '{}'::jsonb AND jsonb_typeof(arguments_json -> 'originalName') = 'string' AND btrim(arguments_json ->> 'originalName') <> '' AND jsonb_typeof(arguments_json -> 'amount') = 'string' AND (arguments_json ->> 'amount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(arguments_json -> 'unit') = 'string' AND btrim(arguments_json ->> 'unit') <> '' AND (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'null' OR (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'string' AND (arguments_json ->> 'canonicalIngredientId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(arguments_json ->> 'canonicalIngredientId') <> '00000000-0000-0000-0000-000000000000')) AND (jsonb_typeof(arguments_json -> 'ingredientKind') = 'null' OR (jsonb_typeof(arguments_json -> 'ingredientKind') = 'string' AND btrim(arguments_json ->> 'ingredientKind') <> '')) AND (jsonb_typeof(arguments_json -> 'purchasedOn') = 'null' OR (jsonb_typeof(arguments_json -> 'purchasedOn') = 'string' AND (arguments_json ->> 'purchasedOn') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'))) IS TRUE";

    public const string ReceiptResultJsonCheckSql =
        "receipt_result_json IS NULL OR ((jsonb_typeof(receipt_result_json) = 'object' AND octet_length(receipt_result_json::text) <= 16384 AND receipt_result_json ?& ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed'] AND (receipt_result_json - ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed']) = '{}'::jsonb AND jsonb_typeof(receipt_result_json -> 'operationId') = 'string' AND (receipt_result_json ->> 'operationId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'operationId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryItemId') = 'string' AND (receipt_result_json ->> 'inventoryItemId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryItemId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryTransactionId') = 'string' AND (receipt_result_json ->> 'inventoryTransactionId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryTransactionId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'receivedAmount') = 'string' AND (receipt_result_json ->> 'receivedAmount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(receipt_result_json -> 'unit') = 'string' AND btrim(receipt_result_json ->> 'unit') <> '' AND jsonb_typeof(receipt_result_json -> 'committedAt') = 'string' AND (receipt_result_json ->> 'committedAt') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})$' AND jsonb_typeof(receipt_result_json -> 'wasReplayed') = 'boolean') IS TRUE)";

    public const string CommandErrorJsonCheckSql =
        "command_error_json IS NULL OR ((jsonb_typeof(command_error_json) = 'object' AND octet_length(command_error_json::text) <= 4096 AND command_error_json ?& ARRAY['kind', 'field'] AND (command_error_json - ARRAY['kind', 'field']) = '{}'::jsonb AND jsonb_typeof(command_error_json -> 'kind') = 'string' AND (command_error_json ->> 'kind') IN ('AuthenticationRequired', 'PermissionDenied', 'InvalidRequest', 'InvalidData', 'NotFound', 'Conflict') AND (jsonb_typeof(command_error_json -> 'field') = 'null' OR (jsonb_typeof(command_error_json -> 'field') = 'string' AND btrim(command_error_json ->> 'field') <> ''))) IS TRUE)";

    public const string StateMatrixCheckSql =
        "((execution_state = 'Prepared' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Executing' AND delivery_state = 'NotReady' AND lease_until IS NOT NULL AND lease_until > updated_at AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'CommitOutcomeUnknown' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Failed' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NOT NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Succeeded' AND receipt_result_json IS NOT NULL AND command_error_json IS NULL AND ((delivery_state = 'Pending' AND lease_until IS NULL AND delivery_failure_code IS NULL) OR (delivery_state = 'Delivering' AND lease_until IS NOT NULL AND lease_until > updated_at AND delivery_failure_code IS NULL) OR (delivery_state = 'Failed' AND lease_until IS NULL AND delivery_failure_code IS NOT NULL) OR (delivery_state = 'Delivered' AND lease_until IS NULL AND delivery_failure_code IS NULL)))) IS TRUE";

    public void Configure(EntityTypeBuilder<InventoryReceiptJournalRow> builder)
    {
        builder.ToTable(
            "inventory_receipt_journal",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_id",
                    "id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_user_id",
                    "user_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_bot_key",
                    "btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_chat_key",
                    "btrim(chat_key) <> '' AND chat_key = btrim(chat_key)"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_thread_key",
                    "thread_key IS NULL OR (btrim(thread_key) <> '' AND thread_key = btrim(thread_key))"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_primary_update_id",
                    "primary_update_id > 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_telegram_message_id",
                    "telegram_message_id > 0"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_correlation_id",
                    "correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_arguments_json",
                    ArgumentsJsonCheckSql
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_idempotency_key",
                    "btrim(idempotency_key) <> '' AND idempotency_key = btrim(idempotency_key) AND octet_length(idempotency_key) BETWEEN 1 AND 256"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_execution_state",
                    "execution_state IN ('Prepared', 'Executing', 'CommitOutcomeUnknown', 'Succeeded', 'Failed')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_delivery_state",
                    "delivery_state IN ('NotReady', 'Pending', 'Delivering', 'Failed', 'Delivered')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_receipt_result_json",
                    ReceiptResultJsonCheckSql
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_command_error_json",
                    CommandErrorJsonCheckSql
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_delivery_failure_code",
                    "delivery_failure_code IS NULL OR delivery_failure_code IN ('delivery_failed', 'delivery_exception')"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_value_concurrency_version",
                    "concurrency_version >= 1"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_timestamps",
                    "updated_at >= created_at"
                );
                table.HasCheckConstraint(
                    "ck_inventory_receipt_journal_state_matrix",
                    StateMatrixCheckSql
                );
            }
        );

        builder.HasKey(x => x.Id).HasName("pk_inventory_receipt_journal");
        builder
            .HasAlternateKey(x => new { x.BotKey, x.Id })
            .HasName("uq_inventory_receipt_journal_bot_id");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.BotKey).HasColumnName("bot_key").HasColumnOrder(2).IsRequired();
        builder.Property(x => x.ChatKey).HasColumnName("chat_key").HasColumnOrder(3).IsRequired();
        builder
            .Property(x => x.ThreadKey)
            .HasColumnName("thread_key")
            .HasColumnOrder(4)
            .IsRequired(false);
        builder
            .Property(x => x.PrimaryUpdateId)
            .HasColumnName("primary_update_id")
            .HasColumnOrder(5)
            .IsRequired();
        builder
            .Property(x => x.TelegramMessageId)
            .HasColumnName("telegram_message_id")
            .HasColumnOrder(6)
            .IsRequired();
        builder
            .Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasColumnOrder(7)
            .IsRequired();
        builder
            .Property(x => x.ArgumentsJson)
            .HasColumnName("arguments_json")
            .HasColumnOrder(8)
            .HasColumnType("jsonb")
            .IsRequired();
        builder
            .Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasColumnOrder(9)
            .IsRequired();
        builder
            .Property(x => x.ExecutionState)
            .HasColumnName("execution_state")
            .HasColumnOrder(10)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.DeliveryState)
            .HasColumnName("delivery_state")
            .HasColumnOrder(11)
            .HasMaxLength(40)
            .IsRequired();
        builder
            .Property(x => x.LeaseUntil)
            .HasColumnName("lease_until")
            .HasColumnOrder(12)
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);
        builder
            .Property(x => x.ReceiptResultJson)
            .HasColumnName("receipt_result_json")
            .HasColumnOrder(13)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.CommandErrorJson)
            .HasColumnName("command_error_json")
            .HasColumnOrder(14)
            .HasColumnType("jsonb")
            .IsRequired(false);
        builder
            .Property(x => x.DeliveryFailureCode)
            .HasColumnName("delivery_failure_code")
            .HasColumnOrder(15)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(16)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(17)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(18)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();

        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_inventory_receipt_journal_owner")
            .IsUnique()
            .HasDatabaseName("uq_inventory_receipt_journal_owner");
        builder
            .HasIndex(
                x => new
                {
                    x.BotKey,
                    x.ChatKey,
                    x.TelegramMessageId,
                },
                "uq_inventory_receipt_journal_bot_chat_message"
            )
            .IsUnique()
            .HasDatabaseName("uq_inventory_receipt_journal_bot_chat_message");
        builder
            .HasIndex(x => x.IdempotencyKey, "uq_inventory_receipt_journal_idempotency_key")
            .IsUnique()
            .HasDatabaseName("uq_inventory_receipt_journal_idempotency_key");
        builder
            .HasIndex(
                x => new { x.BotKey, x.PrimaryUpdateId },
                "uq_inventory_receipt_journal_bot_primary_update"
            )
            .IsUnique()
            .HasDatabaseName("uq_inventory_receipt_journal_bot_primary_update");

        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithMany(x => x.InventoryReceiptJournalItems)
            .HasForeignKey("UserId")
            .HasPrincipalKey("Id")
            .HasConstraintName("fk_inventory_receipt_journal_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
