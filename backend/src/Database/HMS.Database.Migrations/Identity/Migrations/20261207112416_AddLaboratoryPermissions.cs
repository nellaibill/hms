using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HMS.Database.Migrations.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddLaboratoryPermissions : Migration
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
                    { new Guid("27f071d7-97ea-4772-b491-76ff6b4d009f"), "create", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 13, true, false, "laboratory.create", "Create", "laboratory", null, null },
                    { new Guid("ce76989d-1a4b-463b-bd4e-46b54a246b65"), "edit", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 13, true, false, "laboratory.edit", "Edit", "laboratory", null, null }
                });

            // ADR-215: the hospital's "Lab Technician" role (the name LoginTypes maps the
            // labTechnician sign-in to) gets both at once, so the lab can work as soon as the
            // hospital is migrated. Other roles keep the lab through diagnostics.create/edit.
            // Down needs nothing extra: deleting the permissions cascades to role_permissions.
            migrationBuilder.Sql(
                """
                INSERT INTO identity.role_permissions ("RoleId", "PermissionId")
                SELECT r."Id", p."Id"
                FROM identity.roles r
                CROSS JOIN identity.permissions p
                WHERE lower(trim(r."Name")) = 'lab technician'
                  AND NOT r."IsDeleted"
                  AND p."Id" IN ('27f071d7-97ea-4772-b491-76ff6b4d009f', 'ce76989d-1a4b-463b-bd4e-46b54a246b65')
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
                keyValue: new Guid("27f071d7-97ea-4772-b491-76ff6b4d009f"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("ce76989d-1a4b-463b-bd4e-46b54a246b65"));
        }
    }
}
