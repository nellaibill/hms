using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-247: each bill line's place on its bill, so a bill reads (and prints) its lines in the
    /// order they were billed. Existing lines are numbered by when they were saved; lines saved at
    /// the same instant fall back to their id, so their order between themselves is a best guess.
    /// </summary>
    public partial class AddInvoiceLineNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "line_number",
                schema: "billing",
                table: "invoice_line_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                UPDATE billing.invoice_line_items AS l
                SET line_number = n.line_number
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY invoice_id ORDER BY created_at, id) AS line_number
                    FROM billing.invoice_line_items
                ) AS n
                WHERE l.id = n.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "line_number",
                schema: "billing",
                table: "invoice_line_items");
        }
    }
}
