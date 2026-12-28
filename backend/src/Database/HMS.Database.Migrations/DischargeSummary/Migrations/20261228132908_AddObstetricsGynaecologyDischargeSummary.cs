using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.DischargeSummary.Migrations
{
    /// <inheritdoc />
    public partial class AddObstetricsGynaecologyDischargeSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "chosen_template",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "obstetrics_gynaecology",
                schema: "discharge_summary",
                table: "discharge_summaries",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quantity",
                schema: "discharge_summary",
                table: "discharge_medications",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "chosen_template",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "obstetrics_gynaecology",
                schema: "discharge_summary",
                table: "discharge_summaries");

            migrationBuilder.DropColumn(
                name: "quantity",
                schema: "discharge_summary",
                table: "discharge_medications");
        }
    }
}
