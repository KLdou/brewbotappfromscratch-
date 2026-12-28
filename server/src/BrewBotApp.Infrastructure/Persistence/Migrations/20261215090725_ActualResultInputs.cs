using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ActualResultInputs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_brew_measurement_selection_value_role",
                schema: "brew",
                table: "brew_measurement_selection"
            );

            migrationBuilder
                .AddColumn<string>(
                    name: "role",
                    schema: "brew",
                    table: "calculation_measurement_input",
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder
                .AddColumn<Guid>(
                    name: "boil_step_id",
                    schema: "brew",
                    table: "brew_session",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 17);

            migrationBuilder
                .AddColumn<Guid>(
                    name: "boil_step_id",
                    schema: "brew",
                    table: "brew_calculation",
                    type: "uuid",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 29);

            migrationBuilder
                .AddColumn<long>(
                    name: "boil_step_version",
                    schema: "brew",
                    table: "brew_calculation",
                    type: "bigint",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 30);

            migrationBuilder
                .AddColumn<string>(
                    name: "boil_step_status",
                    schema: "brew",
                    table: "brew_calculation",
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 31);

            migrationBuilder
                .AddColumn<DateTimeOffset>(
                    name: "boil_started_at",
                    schema: "brew",
                    table: "brew_calculation",
                    type: "timestamp with time zone",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 32);

            migrationBuilder
                .AddColumn<DateTimeOffset>(
                    name: "boil_ended_at",
                    schema: "brew",
                    table: "brew_calculation",
                    type: "timestamp with time zone",
                    nullable: true
                )
                .Annotation("Relational:ColumnOrder", 33);

            migrationBuilder.AddUniqueConstraint(
                name: "uq_calculation_measurement_input_role",
                schema: "brew",
                table: "calculation_measurement_input",
                columns: new[] { "user_id", "calculation_id", "role" }
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_calculation_measurement_input_value_role",
                schema: "brew",
                table: "calculation_measurement_input",
                sql: "role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_brew_measurement_selection_value_role",
                schema: "brew",
                table: "brew_measurement_selection",
                sql: "role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')"
            );

            migrationBuilder.CreateIndex(
                name: "ix_brew_calculation_history",
                schema: "brew",
                table: "brew_calculation",
                columns: new[] { "user_id", "brew_session_id", "scope", "created_at", "id" },
                descending: new[] { false, false, false, true, true }
            );

            migrationBuilder.CreateIndex(
                name: "ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id",
                schema: "brew",
                table: "brew_calculation",
                columns: new[] { "user_id", "brew_session_id", "boil_step_id" }
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_brew_calculation_boil_step_snapshot",
                schema: "brew",
                table: "brew_calculation",
                sql: "(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL AND boil_started_at IS NULL AND boil_ended_at IS NULL) OR (scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_brew_calculation_value_boil_step_status",
                schema: "brew",
                table: "brew_calculation",
                sql: "boil_step_status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_brew_calculation_value_boil_step_version",
                schema: "brew",
                table: "brew_calculation",
                sql: "boil_step_version >= 1"
            );

            migrationBuilder.AddForeignKey(
                name: "fk_brew_calculation_user_id_brew_session_id_boil_step_id",
                schema: "brew",
                table: "brew_calculation",
                columns: new[] { "user_id", "brew_session_id", "boil_step_id" },
                principalSchema: "brew",
                principalTable: "brew_session_step",
                principalColumns: new[] { "user_id", "brew_session_id", "id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "fk_brew_session_user_id_id_boil_step_id",
                schema: "brew",
                table: "brew_session",
                columns: new[] { "user_id", "id", "boil_step_id" },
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
                    brew.brew_calculation,
                    brew.brew_measurement_selection,
                    brew.brew_session,
                    brew.calculation_measurement_input
                IN ACCESS EXCLUSIVE MODE;

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM brew.calculation_measurement_input
                        WHERE role IS NOT NULL
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261215090725_ActualResultInputs: brew.calculation_measurement_input contains non-null role provenance.'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM brew.brew_session
                        WHERE boil_step_id IS NOT NULL
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261215090725_ActualResultInputs: brew.brew_session contains non-null boil_step_id provenance.'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM brew.brew_calculation
                        WHERE boil_step_id IS NOT NULL
                           OR boil_step_version IS NOT NULL
                           OR boil_step_status IS NOT NULL
                           OR boil_started_at IS NOT NULL
                           OR boil_ended_at IS NOT NULL
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261215090725_ActualResultInputs: brew.brew_calculation contains non-null boil step snapshot provenance.'
                            USING ERRCODE = 'check_violation';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM brew.brew_measurement_selection
                        WHERE role = 'PreBoilGravity'
                    ) THEN
                        RAISE EXCEPTION 'Cannot downgrade 20261215090725_ActualResultInputs: brew.brew_measurement_selection contains PreBoilGravity selections.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """
            );

            migrationBuilder.DropForeignKey(
                name: "fk_brew_calculation_user_id_brew_session_id_boil_step_id",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropForeignKey(
                name: "fk_brew_session_user_id_id_boil_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "uq_calculation_measurement_input_role",
                schema: "brew",
                table: "calculation_measurement_input"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_calculation_measurement_input_value_role",
                schema: "brew",
                table: "calculation_measurement_input"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_brew_measurement_selection_value_role",
                schema: "brew",
                table: "brew_measurement_selection"
            );

            migrationBuilder.DropIndex(
                name: "ix_brew_calculation_history",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropIndex(
                name: "ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_brew_calculation_boil_step_snapshot",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_brew_calculation_value_boil_step_status",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_brew_calculation_value_boil_step_version",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropColumn(
                name: "role",
                schema: "brew",
                table: "calculation_measurement_input"
            );

            migrationBuilder.DropColumn(
                name: "boil_step_id",
                schema: "brew",
                table: "brew_session"
            );

            migrationBuilder.DropColumn(
                name: "boil_ended_at",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropColumn(
                name: "boil_started_at",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropColumn(
                name: "boil_step_id",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropColumn(
                name: "boil_step_status",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.DropColumn(
                name: "boil_step_version",
                schema: "brew",
                table: "brew_calculation"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_brew_measurement_selection_value_role",
                schema: "brew",
                table: "brew_measurement_selection",
                sql: "role IN ('OG', 'FG', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')"
            );
        }
    }
}
