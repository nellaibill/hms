using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.DischargeSummary.Migrations
{
    /// <inheritdoc />
    public partial class AddOrthopaedicDischargeSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "developmental_history",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "head_to_foot_examination",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "immunization_history",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "procedures_done",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "report_header",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scrub_nurse",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "frequency",
                schema: "discharge_summary",
                table: "discharge_medications",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "developmental_history",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "head_to_foot_examination",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "immunization_history",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "procedures_done",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "report_header",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "scrub_nurse",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "frequency",
                schema: "discharge_summary",
                table: "discharge_medications");
        }
    }
}
