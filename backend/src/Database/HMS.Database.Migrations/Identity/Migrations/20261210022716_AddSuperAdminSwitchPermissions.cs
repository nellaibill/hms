using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HMS.Database.Migrations.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddSuperAdminSwitchPermissions : Migration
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
                    { new Guid("0788c483-51bb-40c8-959b-21a1783338e9"), "reference-data", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.reference-data", "Hospital Reference Data", "identity-administration", null, null },
                    { new Guid("38b8e51d-900d-4ee7-ba9c-aab97e5d1f18"), "patient-fields", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.patient-fields", "Patient Registration Fields", "identity-administration", null, null },
                    { new Guid("4f77ae46-1e81-477c-b573-38fe90a8cdf8"), "backup", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.backup", "Backup", "identity-administration", null, null },
                    { new Guid("aec3480d-e25f-411f-9b25-5ac0f1c91655"), "reports-visibility", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.reports-visibility", "Reports Visibility", "identity-administration", null, null },
                    { new Guid("dbef28d9-dabc-4f47-9a8e-3dc88b1d5bfe"), "billing-approvals", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.billing-approvals", "Billing Approvals", "identity-administration", null, null },
                    { new Guid("f12a1348-dce5-452e-aadf-059e0f82250c"), "activity-log", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.activity-log", "Activity Log", "identity-administration", null, null },
                    { new Guid("f65b83d8-1140-4a1d-a2e4-75dbf96aa347"), "branding", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.branding", "Theme & Branding", "identity-administration", null, null },
                    { new Guid("fb78f16a-f1e3-45e6-85a4-f2f68c5edd2c"), "view-profit", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "finance-billing.view-profit", "See Profit", "finance-billing", null, null }
                });

            // ADR-236: no role gets these on install, so nothing changes until a Super Admin switches
            // one on (Roles page). The Super Admin role gets them from SuperAdminPermissionSync after
            // Migrate, and every check also lets a Super Admin sign-in through, so an open session
            // keeps working before it signs in again. Down needs nothing extra.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("0788c483-51bb-40c8-959b-21a1783338e9"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("38b8e51d-900d-4ee7-ba9c-aab97e5d1f18"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("4f77ae46-1e81-477c-b573-38fe90a8cdf8"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("aec3480d-e25f-411f-9b25-5ac0f1c91655"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("dbef28d9-dabc-4f47-9a8e-3dc88b1d5bfe"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("f12a1348-dce5-452e-aadf-059e0f82250c"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("f65b83d8-1140-4a1d-a2e4-75dbf96aa347"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("fb78f16a-f1e3-45e6-85a4-f2f68c5edd2c"));
        }
    }
}
