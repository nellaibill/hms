using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Laboratory.Migrations
{
    /// <summary>
    /// ADR-270: lab_orders.results_saved_at, when results were last saved on the order (Save
    /// result) — the lab report's Report Generation Time. Orders saved before this column was
    /// added are filled from the order's own audit events: the last time any of its tests still
    /// on the order had results saved (ResultDraftSaved), was verified (Verified; result entry
    /// verifies on save) or had its results edited (ResultsEdited). Orders with no results stay
    /// null. Down drops the column.
    /// </summary>
    public partial class AddLabOrderResultsSavedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "results_saved_at",
                schema: "laboratory",
                table: "lab_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE laboratory.lab_orders o
                SET results_saved_at = saved.last_saved_at
                FROM (
                    SELECT i.lab_order_id, max(e.occurred_at) AS last_saved_at
                    FROM laboratory.lab_order_items i
                    JOIN laboratory.lab_order_item_events e ON e.lab_order_item_id = i.id
                    WHERE NOT i.is_deleted
                      AND NOT e.is_deleted
                      AND e.event_type IN ('ResultDraftSaved', 'Verified', 'ResultsEdited')
                    GROUP BY i.lab_order_id
                ) saved
                WHERE saved.lab_order_id = o.id
                  AND o.results_saved_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "results_saved_at",
                schema: "laboratory",
                table: "lab_orders");
        }
    }
}
