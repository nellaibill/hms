using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-257: the IP advance a final-bill line was paid from, so collections count that money
    /// once, on the day the advance was taken. Existing payments were all taken at the counter,
    /// so they stay null.
    /// </summary>
    public partial class AddPaymentAdvanceId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "advance_id",
                schema: "billing",
                table: "payments",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "advance_id",
                schema: "billing",
                table: "payments");
        }
    }
}
