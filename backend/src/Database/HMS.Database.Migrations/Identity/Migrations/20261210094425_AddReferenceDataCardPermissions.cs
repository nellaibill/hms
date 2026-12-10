using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HMS.Database.Migrations.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceDataCardPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("0788c483-51bb-40c8-959b-21a1783338e9"));

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "Id", "Action", "CreatedAt", "CreatedBy", "DeletedAt", "DeletedBy", "DisplayOrder", "IsActive", "IsDeleted", "Key", "Label", "Module", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { new Guid("02d30576-d125-4ce1-9172-27f424db303b"), "ref-consultation-types", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-consultation-types", "Reference Data: Consultation Types", "identity-administration", null, null },
                    { new Guid("3e8ed89e-8426-4cb1-b372-341d189e1cba"), "ref-diagnoses", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-diagnoses", "Reference Data: Diagnoses", "identity-administration", null, null },
                    { new Guid("52e6d1fb-339c-4435-9e43-af75a285a6cc"), "ref-pharmacy-inventory", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-pharmacy-inventory", "Reference Data: Pharmacy & Inventory", "identity-administration", null, null },
                    { new Guid("560bcb3d-d567-49f6-8607-a98ce5ebc353"), "ref-price-list", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-price-list", "Reference Data: Price List", "identity-administration", null, null },
                    { new Guid("61ea513d-9bbd-4b95-8bc0-7779c77d0e4b"), "ref-designations", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-designations", "Reference Data: Designations", "identity-administration", null, null },
                    { new Guid("a46ac64f-d2dd-4ad8-963b-9cd7c930bdca"), "ref-departments", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-departments", "Reference Data: Departments", "identity-administration", null, null },
                    { new Guid("be92654b-bf62-43ee-afb4-3bb135754984"), "ref-consultants", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-consultants", "Reference Data: Consultants", "identity-administration", null, null },
                    { new Guid("c731bb44-3e78-437a-9d8d-f67592559459"), "ref-external-labs", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-external-labs", "Reference Data: External Labs", "identity-administration", null, null },
                    { new Guid("d14bfe22-974c-4d01-99b0-b9f99fa914e5"), "ref-appointment-types", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-appointment-types", "Reference Data: Appointment Types", "identity-administration", null, null },
                    { new Guid("e9e2c428-e9eb-4689-9417-98e40df7aaa7"), "ref-finance", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-finance", "Reference Data: Finance", "identity-administration", null, null },
                    { new Guid("eba439cc-9386-4cbf-8ab3-fcbabf3c923b"), "ref-diagnostic-categories", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-diagnostic-categories", "Reference Data: Diagnostic Categories", "identity-administration", null, null },
                    { new Guid("f54a73cb-9266-4a0d-89b6-4096522b1a3a"), "ref-employees", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.ref-employees", "Reference Data: Employees", "identity-administration", null, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("02d30576-d125-4ce1-9172-27f424db303b"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("3e8ed89e-8426-4cb1-b372-341d189e1cba"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("52e6d1fb-339c-4435-9e43-af75a285a6cc"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("560bcb3d-d567-49f6-8607-a98ce5ebc353"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("61ea513d-9bbd-4b95-8bc0-7779c77d0e4b"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("a46ac64f-d2dd-4ad8-963b-9cd7c930bdca"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("be92654b-bf62-43ee-afb4-3bb135754984"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("c731bb44-3e78-437a-9d8d-f67592559459"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("d14bfe22-974c-4d01-99b0-b9f99fa914e5"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("e9e2c428-e9eb-4689-9417-98e40df7aaa7"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("eba439cc-9386-4cbf-8ab3-fcbabf3c923b"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "Id",
                keyValue: new Guid("f54a73cb-9266-4a0d-89b6-4096522b1a3a"));

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "Id", "Action", "CreatedAt", "CreatedBy", "DeletedAt", "DeletedBy", "DisplayOrder", "IsActive", "IsDeleted", "Key", "Label", "Module", "UpdatedAt", "UpdatedBy" },
                values: new object[] { new Guid("0788c483-51bb-40c8-959b-21a1783338e9"), "reference-data", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), null, null, null, 6, true, false, "identity-administration.reference-data", "Hospital Reference Data", "identity-administration", null, null });
        }
    }
}
