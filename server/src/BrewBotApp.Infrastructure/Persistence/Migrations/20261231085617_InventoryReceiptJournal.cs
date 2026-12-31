using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventoryReceiptJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inventory_receipt_journal",
                schema: "brew",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bot_key = table.Column<string>(type: "text", nullable: false),
                    chat_key = table.Column<string>(type: "text", nullable: false),
                    thread_key = table.Column<string>(type: "text", nullable: true),
                    primary_update_id = table.Column<long>(type: "bigint", nullable: false),
                    telegram_message_id = table.Column<long>(type: "bigint", nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arguments_json = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    execution_state = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: false
                    ),
                    delivery_state = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: false
                    ),
                    lease_until = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    receipt_result_json = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    command_error_json = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    delivery_failure_code = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: true
                    ),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false,
                        defaultValueSql: "CURRENT_TIMESTAMP"
                    ),
                    updated_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false,
                        defaultValueSql: "CURRENT_TIMESTAMP"
                    ),
                    concurrency_version = table.Column<long>(
                        type: "bigint",
                        nullable: false,
                        defaultValueSql: "1"
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_receipt_journal", x => x.id);
                    table.UniqueConstraint(
                        "uq_inventory_receipt_journal_bot_chat_message",
                        x => new
                        {
                            x.bot_key,
                            x.chat_key,
                            x.telegram_message_id,
                        }
                    );
                    table.UniqueConstraint(
                        "uq_inventory_receipt_journal_bot_id",
                        x => new { x.bot_key, x.id }
                    );
                    table.UniqueConstraint(
                        "uq_inventory_receipt_journal_bot_primary_update",
                        x => new { x.bot_key, x.primary_update_id }
                    );
                    table.UniqueConstraint(
                        "uq_inventory_receipt_journal_idempotency_key",
                        x => x.idempotency_key
                    );
                    table.UniqueConstraint(
                        "uq_inventory_receipt_journal_owner",
                        x => new { x.user_id, x.id }
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_state_matrix",
                        "((execution_state = 'Prepared' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Executing' AND delivery_state = 'NotReady' AND lease_until IS NOT NULL AND lease_until > updated_at AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'CommitOutcomeUnknown' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Failed' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NOT NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Succeeded' AND receipt_result_json IS NOT NULL AND command_error_json IS NULL AND ((delivery_state = 'Pending' AND lease_until IS NULL AND delivery_failure_code IS NULL) OR (delivery_state = 'Delivering' AND lease_until IS NOT NULL AND lease_until > updated_at AND delivery_failure_code IS NULL) OR (delivery_state = 'Failed' AND lease_until IS NULL AND delivery_failure_code IS NOT NULL) OR (delivery_state = 'Delivered' AND lease_until IS NULL AND delivery_failure_code IS NULL)))) IS TRUE"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_timestamps",
                        "updated_at >= created_at"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_arguments_json",
                        "(jsonb_typeof(arguments_json) = 'object' AND octet_length(arguments_json::text) <= 16384 AND arguments_json ?& ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn'] AND (arguments_json - ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn']) = '{}'::jsonb AND jsonb_typeof(arguments_json -> 'originalName') = 'string' AND btrim(arguments_json ->> 'originalName') <> '' AND jsonb_typeof(arguments_json -> 'amount') = 'string' AND (arguments_json ->> 'amount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(arguments_json -> 'unit') = 'string' AND btrim(arguments_json ->> 'unit') <> '' AND (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'null' OR (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'string' AND (arguments_json ->> 'canonicalIngredientId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(arguments_json ->> 'canonicalIngredientId') <> '00000000-0000-0000-0000-000000000000')) AND (jsonb_typeof(arguments_json -> 'ingredientKind') = 'null' OR (jsonb_typeof(arguments_json -> 'ingredientKind') = 'string' AND btrim(arguments_json ->> 'ingredientKind') <> '')) AND (jsonb_typeof(arguments_json -> 'purchasedOn') = 'null' OR (jsonb_typeof(arguments_json -> 'purchasedOn') = 'string' AND (arguments_json ->> 'purchasedOn') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'))) IS TRUE"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_bot_key",
                        "btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_chat_key",
                        "btrim(chat_key) <> '' AND chat_key = btrim(chat_key)"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_command_error_json",
                        "command_error_json IS NULL OR ((jsonb_typeof(command_error_json) = 'object' AND octet_length(command_error_json::text) <= 4096 AND command_error_json ?& ARRAY['kind', 'field'] AND (command_error_json - ARRAY['kind', 'field']) = '{}'::jsonb AND jsonb_typeof(command_error_json -> 'kind') = 'string' AND (command_error_json ->> 'kind') IN ('AuthenticationRequired', 'PermissionDenied', 'InvalidRequest', 'InvalidData', 'NotFound', 'Conflict') AND (jsonb_typeof(command_error_json -> 'field') = 'null' OR (jsonb_typeof(command_error_json -> 'field') = 'string' AND btrim(command_error_json ->> 'field') <> ''))) IS TRUE)"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_concurrency_version",
                        "concurrency_version >= 1"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_correlation_id",
                        "correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_delivery_failure_code",
                        "delivery_failure_code IS NULL OR delivery_failure_code IN ('delivery_failed', 'delivery_exception')"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_delivery_state",
                        "delivery_state IN ('NotReady', 'Pending', 'Delivering', 'Failed', 'Delivered')"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_execution_state",
                        "execution_state IN ('Prepared', 'Executing', 'CommitOutcomeUnknown', 'Succeeded', 'Failed')"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_id",
                        "id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_idempotency_key",
                        "btrim(idempotency_key) <> '' AND idempotency_key = btrim(idempotency_key) AND octet_length(idempotency_key) BETWEEN 1 AND 256"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_primary_update_id",
                        "primary_update_id > 0"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_receipt_result_json",
                        "receipt_result_json IS NULL OR ((jsonb_typeof(receipt_result_json) = 'object' AND octet_length(receipt_result_json::text) <= 16384 AND receipt_result_json ?& ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed'] AND (receipt_result_json - ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed']) = '{}'::jsonb AND jsonb_typeof(receipt_result_json -> 'operationId') = 'string' AND (receipt_result_json ->> 'operationId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'operationId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryItemId') = 'string' AND (receipt_result_json ->> 'inventoryItemId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryItemId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryTransactionId') = 'string' AND (receipt_result_json ->> 'inventoryTransactionId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryTransactionId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'receivedAmount') = 'string' AND (receipt_result_json ->> 'receivedAmount') ~ '^-?[0-9]+(\\.[0-9]+)?$' AND jsonb_typeof(receipt_result_json -> 'unit') = 'string' AND btrim(receipt_result_json ->> 'unit') <> '' AND jsonb_typeof(receipt_result_json -> 'committedAt') = 'string' AND (receipt_result_json ->> 'committedAt') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})$' AND jsonb_typeof(receipt_result_json -> 'wasReplayed') = 'boolean') IS TRUE)"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_telegram_message_id",
                        "telegram_message_id > 0"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_thread_key",
                        "thread_key IS NULL OR (btrim(thread_key) <> '' AND thread_key = btrim(thread_key))"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_value_user_id",
                        "user_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.ForeignKey(
                        name: "fk_inventory_receipt_journal_user_id",
                        column: x => x.user_id,
                        principalSchema: "brew",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "inventory_receipt_journal_update",
                schema: "brew",
                columns: table => new
                {
                    bot_key = table.Column<string>(type: "text", nullable: false),
                    update_id = table.Column<long>(type: "bigint", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false,
                        defaultValueSql: "CURRENT_TIMESTAMP"
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "pk_inventory_receipt_journal_update",
                        x => new { x.bot_key, x.update_id }
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_update_value_bot_key",
                        "btrim(bot_key) <> '' AND bot_key = btrim(bot_key)"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_update_value_journal_id",
                        "journal_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.CheckConstraint(
                        "ck_inventory_receipt_journal_update_value_update_id",
                        "update_id > 0"
                    );
                    table.ForeignKey(
                        name: "fk_inventory_receipt_journal_update_journal",
                        columns: x => new { x.bot_key, x.journal_id },
                        principalSchema: "brew",
                        principalTable: "inventory_receipt_journal",
                        principalColumns: new[] { "bot_key", "id" },
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_inventory_receipt_journal_update_journal",
                schema: "brew",
                table: "inventory_receipt_journal_update",
                columns: new[] { "bot_key", "journal_id" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                LOCK TABLE brew.inventory_receipt_journal_update, brew.inventory_receipt_journal IN ACCESS EXCLUSIVE MODE;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM brew.inventory_receipt_journal_update
                    ) OR EXISTS (
                        SELECT 1
                        FROM brew.inventory_receipt_journal
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261231085617_InventoryReceiptJournal: journal tables are not empty.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropTable(name: "inventory_receipt_journal_update", schema: "brew");

            migrationBuilder.DropTable(name: "inventory_receipt_journal", schema: "brew");
        }
    }
}
