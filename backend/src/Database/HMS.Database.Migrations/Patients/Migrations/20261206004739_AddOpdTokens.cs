using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Patients.Migrations
{
    /// <inheritdoc />
    public partial class AddOpdTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "token_date",
                schema: "patients",
                table: "patient_visit_consultations",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "token_number",
                schema: "patients",
                table: "patient_visit_consultations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "token_queue",
                schema: "patients",
                table: "patient_visit_consultations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "opd_token_counters",
                schema: "patients",
                columns: table => new
                {
                    token_date = table.Column<DateOnly>(type: "date", nullable: false),
                    consultant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    queue = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_opd_token_counters", x => new { x.token_date, x.consultant_id, x.queue });
                });

            migrationBuilder.CreateIndex(
                name: "ux_patient_visit_consultations_token",
                schema: "patients",
                table: "patient_visit_consultations",
                columns: new[] { "token_date", "consultant_id", "token_queue", "token_number" },
                unique: true,
                filter: "token_number IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opd_token_counters",
                schema: "patients");

            migrationBuilder.DropIndex(
                name: "ux_patient_visit_consultations_token",
                schema: "patients",
                table: "patient_visit_consultations");

            migrationBuilder.DropColumn(
                name: "token_date",
                schema: "patients",
                table: "patient_visit_consultations");

            migrationBuilder.DropColumn(
                name: "token_number",
                schema: "patients",
                table: "patient_visit_consultations");

            migrationBuilder.DropColumn(
                name: "token_queue",
                schema: "patients",
                table: "patient_visit_consultations");
        }
    }
}
