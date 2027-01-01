using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Masters.Migrations
{
    /// <inheritdoc />
    public partial class AddLabHospitalShare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "hospital_share_percent",
                schema: "masters",
                table: "diagnostic_services",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "hospital_share_percent",
                schema: "masters",
                table: "diagnostic_packages",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "provider_id",
                schema: "masters",
                table: "diagnostic_packages",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hospital_share_percent",
                schema: "masters",
                table: "diagnostic_services");

            migrationBuilder.DropColumn(
                name: "hospital_share_percent",
                schema: "masters",
                table: "diagnostic_packages");

            migrationBuilder.DropColumn(
                name: "provider_id",
                schema: "masters",
                table: "diagnostic_packages");
        }
    }
}
