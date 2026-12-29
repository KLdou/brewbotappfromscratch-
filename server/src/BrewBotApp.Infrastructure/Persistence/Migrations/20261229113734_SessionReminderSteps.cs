using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SessionReminderSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_value_kind",
                schema: "brew",
                table: "notification"
            );

            migrationBuilder
                .AddColumn<Guid>(
                    name: "mash_in_step_id",
                    schema: "brew",
                    table: "brew_session",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 18);

            migrationBuilder
                .AddColumn<Guid>(
                    name: "mash_out_step_id",
                    schema: "brew",
                    table: "brew_session",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 19);

            migrationBuilder
                .AddColumn<Guid>(
                    name: "gravity_check_step_id",
                    schema: "brew",
                    table: "brew_session",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 20);

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_checkpoint_target",
                schema: "brew",
                table: "notification",
                sql: "(kind <> 'WaterSalts' OR (brew_session_id IS NOT NULL AND step_id IS NULL)) AND (kind NOT IN ('BoilGravity', 'FinalWortGravity', 'IodineTest') OR step_id IS NOT NULL)"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_value_kind",
                schema: "brew",
                table: "notification",
                sql: "kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom', 'WaterSalts', 'BoilGravity', 'FinalWortGravity', 'IodineTest')"
            );

            migrationBuilder.AddForeignKey(
                name: "fk_brew_session_user_id_id_gravity_check_step_id",
                schema: "brew",
                table: "brew_session",
                columns: new[] { "user_id", "id", "gravity_check_step_id" },
                principalSchema: "brew",
                principalTable: "brew_session_step",
                principalColumns: new[] { "user_id", "brew_session_id", "id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "fk_brew_session_user_id_id_mash_in_step_id",
                schema: "brew",
                table: "brew_session",
                columns: new[] { "user_id", "id", "mash_in_step_id" },
                principalSchema: "brew",
                principalTable: "brew_session_step",
                principalColumns: new[] { "user_id", "brew_session_id", "id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "fk_brew_session_user_id_id_mash_out_step_id",
                schema: "brew",
                table: "brew_session",
                columns: new[] { "user_id", "id", "mash_out_step_id" },
                principalSchema: "brew",
                principalTable: "brew_session_step",
                principalColumns: new[] { "user_id", "brew_session_id", "id" },
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                LOCK TABLE
                    brew.brew_session,
                    brew.notification
                IN ACCESS EXCLUSIVE MODE;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM brew.brew_session
                        WHERE mash_in_step_id IS NOT NULL
                           OR mash_out_step_id IS NOT NULL
                           OR gravity_check_step_id IS NOT NULL
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261229113734_SessionReminderSteps: brew.brew_session contains non-null checkpoint step selections.'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM brew.notification
                        WHERE kind IN ('WaterSalts', 'BoilGravity', 'FinalWortGravity', 'IodineTest')
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261229113734_SessionReminderSteps: brew.notification contains new checkpoint notification kinds.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropForeignKey(
                name: "fk_brew_session_user_id_id_gravity_check_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropForeignKey(
                name: "fk_brew_session_user_id_id_mash_in_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropForeignKey(
                name: "fk_brew_session_user_id_id_mash_out_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_checkpoint_target",
                schema: "brew",
                table: "notification"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_value_kind",
                schema: "brew",
                table: "notification"
            );

            migrationBuilder.DropColumn(
                name: "gravity_check_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropColumn(
                name: "mash_in_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropColumn(
                name: "mash_out_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_value_kind",
                schema: "brew",
                table: "notification",
                sql: "kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom')"
            );
        }
    }
}
