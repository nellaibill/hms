using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HMS.Database.Migrations.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingDetailPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "Id", "Action", "CreatedAt", "CreatedBy", "DeletedAt", "DeletedBy", "DisplayOrder", "IsActive", "IsDeleted", "Key", "Label", "Module", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { new Guid("00ca7126-0eb7-4e72-bbd7-01d315260095"), "bill-injection", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-injection", "Bill Injection", "finance-billing", null, null },
                    { new Guid("013d04c8-4672-4615-b7b6-bdde4892fb38"), "cancel-approve", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.cancel-approve", "Approve Cancellations", "finance-billing", null, null },
                    { new Guid("1527d3dd-7f12-4c5c-b9b7-c5e8cb3f1f57"), "bill-laboratory", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-laboratory", "Bill Laboratory", "finance-billing", null, null },
                    { new Guid("32e3aab8-96c0-42ef-a7f5-ea285d67daec"), "bill-cancel-any-day", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-cancel-any-day", "Cancel Any Day's Bills", "finance-billing", null, null },
                    { new Guid("4190a817-c216-4ad8-a548-723a319b184f"), "bill-consultation", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-consultation", "Bill Consultation", "finance-billing", null, null },
                    { new Guid("5264331c-9c4a-4a93-bbf8-a1cdccb58756"), "bill-cancel", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-cancel", "Cancel Today's Bills", "finance-billing", null, null },
                    { new Guid("673041f7-d372-4cf2-845a-b06b18c152ed"), "bill-procedure", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-procedure", "Bill Procedure", "finance-billing", null, null },
                    { new Guid("6ab25382-6998-4b91-a8bb-36827a28e797"), "bill-edit-any-day", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-edit-any-day", "Edit Any Day's Bills", "finance-billing", null, null },
                    { new Guid("b1be24c6-b8e5-46de-ba98-a02e1cbb41bd"), "bill-file", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-file", "Bill File", "finance-billing", null, null },
                    { new Guid("b9007fa0-1671-4591-a209-c4690737570f"), "bill-edit", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-edit", "Edit Today's Bills", "finance-billing", null, null },
                    { new Guid("ca46b44e-db3d-4a6f-8248-8094d0a8a5c6"), "bill-radiology", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.bill-radiology", "Bill Radiology", "finance-billing", null, null }
                });

            // ADR-232: nothing changes for a role on the day this is installed. A role that can
            // bill (finance-billing.create) keeps every service plus Edit Bill and Cancel Bill
            // for today's bills; the hospital's "Admin" / "Hospital Administrator" role keeps
            // any day's edit and cancel (ADR-228). "Approve cancellation requests" stays the
            // Super Admin's (SuperAdminPermissionSync gives that role every key after Migrate)
            // until a Super Admin switches it on for another role. Down needs nothing extra:
            // deleting the permissions cascades to role_permissions.
            migrationBuilder.Sql(
                """
                INSERT INTO identity.role_permissions ("RoleId", "PermissionId")
                SELECT DISTINCT rp."RoleId", p."Id"
                FROM identity.role_permissions rp
                JOIN identity.permissions billing ON billing."Id" = rp."PermissionId" AND billing."Key" = 'finance-billing.create'
                JOIN identity.roles r ON r."Id" = rp."RoleId" AND NOT r."IsDeleted"
                CROSS JOIN identity.permissions p
                WHERE p."Key" IN (
                    'finance-billing.bill-consultation', 'finance-billing.bill-file', 'finance-billing.bill-radiology',
                    'finance-billing.bill-laboratory', 'finance-billing.bill-procedure', 'finance-billing.bill-injection',
                    'finance-billing.bill-edit', 'finance-billing.bill-cancel')
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions ("RoleId", "PermissionId")
                SELECT r."Id", p."Id"
                FROM identity.roles r
                CROSS JOIN identity.permissions p
                WHERE lower(trim(r."Name")) IN ('admin', 'hospital administrator')
                  AND NOT r."IsDeleted"
                  AND p."Key" IN ('finance-billing.bill-edit-any-day', 'finance-billing.bill-cancel-any-day')
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("00ca7126-0eb7-4e72-bbd7-01d315260095"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("013d04c8-4672-4615-b7b6-bdde4892fb38"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("1527d3dd-7f12-4c5c-b9b7-c5e8cb3f1f57"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("32e3aab8-96c0-42ef-a7f5-ea285d67daec"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("4190a817-c216-4ad8-a548-723a319b184f"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("5264331c-9c4a-4a93-bbf8-a1cdccb58756"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("673041f7-d372-4cf2-845a-b06b18c152ed"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("6ab25382-6998-4b91-a8bb-36827a28e797"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("b1be24c6-b8e5-46de-ba98-a02e1cbb41bd"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("b9007fa0-1671-4591-a209-c4690737570f"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("ca46b44e-db3d-4a6f-8248-8094d0a8a5c6"));
        }
    }
}
