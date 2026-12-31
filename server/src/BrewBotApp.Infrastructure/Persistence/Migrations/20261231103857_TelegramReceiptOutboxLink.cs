using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TelegramReceiptOutboxLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // uq_inventory_receipt_journal_owner already exists as a UNIQUE CONSTRAINT from
            // 20261231085617_InventoryReceiptJournal; only the EF metadata promoted it to an alternate key.
            migrationBuilder
                .AddColumn<Guid>(
                    name: "receipt_journal_id",
                    schema: "brew",
                    table: "telegram_reply_outbox",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 12);

            migrationBuilder.CreateIndex(
                name: "ix_telegram_reply_outbox_receipt_journal",
                schema: "brew",
                table: "telegram_reply_outbox",
                column: "receipt_journal_id",
                unique: true,
                filter: "receipt_journal_id IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "ix_telegram_reply_outbox_ref_user_id_receipt_journal_id",
                schema: "brew",
                table: "telegram_reply_outbox",
                columns: new[] { "user_id", "receipt_journal_id" }
            );

            migrationBuilder.AddForeignKey(
                name: "fk_telegram_reply_outbox_user_id_receipt_journal_id",
                schema: "brew",
                table: "telegram_reply_outbox",
                columns: new[] { "user_id", "receipt_journal_id" },
                principalSchema: "brew",
                principalTable: "inventory_receipt_journal",
                principalColumns: new[] { "user_id", "id" },
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                LOCK TABLE brew.telegram_reply_outbox IN ACCESS EXCLUSIVE MODE;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM brew.telegram_reply_outbox
                        WHERE receipt_journal_id IS NOT NULL
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261231103857_TelegramReceiptOutboxLink: linked receipt outbox rows exist.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropForeignKey(
                name: "fk_telegram_reply_outbox_user_id_receipt_journal_id",
                schema: "brew",
                table: "telegram_reply_outbox"
            );

            migrationBuilder.DropIndex(
                name: "ix_telegram_reply_outbox_receipt_journal",
                schema: "brew",
                table: "telegram_reply_outbox"
            );

            migrationBuilder.DropIndex(
                name: "ix_telegram_reply_outbox_ref_user_id_receipt_journal_id",
                schema: "brew",
                table: "telegram_reply_outbox"
            );

            migrationBuilder.DropColumn(
                name: "receipt_journal_id",
                schema: "brew",
                table: "telegram_reply_outbox"
            );
        }
    }
}
