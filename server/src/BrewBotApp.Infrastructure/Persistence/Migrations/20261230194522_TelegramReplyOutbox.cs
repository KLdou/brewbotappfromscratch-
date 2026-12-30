using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TelegramReplyOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "telegram_reply_outbox",
                schema: "brew",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plain_text = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: false
                    ),
                    attempts = table.Column<int>(
                        type: "integer",
                        nullable: false,
                        defaultValueSql: "0"
                    ),
                    lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    sent_telegram_message_id = table.Column<long>(type: "bigint", nullable: true),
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
                    table.PrimaryKey("pk_telegram_reply_outbox", x => x.id);
                    table.UniqueConstraint(
                        "uq_telegram_reply_outbox_owner",
                        x => new { x.user_id, x.id }
                    );
                    table.UniqueConstraint("uq_telegram_reply_outbox_message", x => x.message_id);
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_attempts_by_status",
                        "status = 'Pending' OR attempts >= 1"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_lease_state",
                        "(status = 'Claimed' AND lease_token IS NOT NULL AND lease_token <> '00000000-0000-0000-0000-000000000000'::uuid AND lease_until IS NOT NULL AND lease_until > updated_at) OR (status <> 'Claimed' AND lease_token IS NULL AND lease_until IS NULL)"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_sent_message_id",
                        "(status = 'Sent' AND sent_telegram_message_id IS NOT NULL AND sent_telegram_message_id > 0) OR (status <> 'Sent' AND sent_telegram_message_id IS NULL)"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_timestamps",
                        "updated_at >= created_at"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_value_attempts",
                        "attempts >= 0"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_value_concurrency_version",
                        "concurrency_version >= 1"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_value_plain_text",
                        "btrim(plain_text) <> '' AND char_length(plain_text) <= 4096"
                    );
                    table.CheckConstraint(
                        "ck_telegram_reply_outbox_value_status",
                        "status IN ('Pending', 'Claimed', 'Sent', 'Suppressed')"
                    );
                    table.ForeignKey(
                        name: "fk_telegram_reply_outbox_user_id",
                        column: x => x.user_id,
                        principalSchema: "brew",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "fk_telegram_reply_outbox_user_id_message_id",
                        columns: x => new { x.user_id, x.message_id },
                        principalSchema: "brew",
                        principalTable: "conversation_message",
                        principalColumns: new[] { "user_id", "id" },
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_telegram_reply_outbox_work",
                schema: "brew",
                table: "telegram_reply_outbox",
                columns: new[] { "status", "lease_until", "created_at", "id" }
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
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261230194522_TelegramReplyOutbox: brew.telegram_reply_outbox is not empty.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropTable(name: "telegram_reply_outbox", schema: "brew");
        }
    }
}
