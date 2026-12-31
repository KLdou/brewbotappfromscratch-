using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiQuotaReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_quota_reservation",
                schema: "brew",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usage_day = table.Column<DateOnly>(type: "date", nullable: false),
                    resource = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: false
                    ),
                    reserved_units = table.Column<int>(type: "integer", nullable: false),
                    charged_units = table.Column<long>(type: "bigint", nullable: true),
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
                    table.PrimaryKey("pk_ai_quota_reservation", x => x.id);
                    table.UniqueConstraint(
                        "uq_ai_quota_reservation_owner",
                        x => new { x.user_id, x.id }
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_timestamps",
                        "updated_at >= created_at"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_charged_units",
                        "charged_units IS NULL OR charged_units >= 0"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_concurrency_version",
                        "concurrency_version >= 1"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_correlation_id",
                        "correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_id",
                        "id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_reserved_units",
                        "reserved_units > 0"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_resource",
                        "resource IN ('Tokens', 'AudioSeconds')"
                    );
                    table.CheckConstraint(
                        "ck_ai_quota_reservation_value_user_id",
                        "user_id <> '00000000-0000-0000-0000-000000000000'::uuid"
                    );
                    table.ForeignKey(
                        name: "fk_ai_quota_reservation_user_id",
                        column: x => x.user_id,
                        principalSchema: "brew",
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_ai_quota_reservation_usage_day",
                schema: "brew",
                table: "ai_quota_reservation",
                columns: new[] { "user_id", "usage_day", "resource" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                LOCK TABLE brew.ai_quota_reservation IN ACCESS EXCLUSIVE MODE;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM brew.ai_quota_reservation
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261231040645_AiQuotaReservation: brew.ai_quota_reservation is not empty.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropTable(name: "ai_quota_reservation", schema: "brew");
        }
    }
}
