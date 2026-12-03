using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Branding.Migrations
{
    /// <inheritdoc />
    public partial class AddBrandingReceptionistAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "receptionist_access",
                schema: "branding",
                table: "branding_settings",
                type: "jsonb",
                nullable: true);

            // Data fix (ADR-176): the user asked for the Price List to be shown to the
            // Receptionist from the start, so every hospital's existing branding row gets it
            // switched on. The JSON matches how BrandingService serializes
            // ReceptionistAccessSettings (System.Text.Json defaults: PascalCase names). A hospital
            // with no branding row yet starts with nothing shown, like every other switch.
            migrationBuilder.Sql(
                """
                UPDATE branding.branding_settings
                SET receptionist_access = '{"VisibleReferenceData":["price-list"]}'::jsonb
                WHERE receptionist_access IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "receptionist_access",
                schema: "branding",
                table: "branding_settings");
        }
    }
}
