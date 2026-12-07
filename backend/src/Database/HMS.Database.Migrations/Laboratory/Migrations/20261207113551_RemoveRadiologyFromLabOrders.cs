using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Laboratory.Migrations
{
    /// <summary>
    /// ADR-216: bills used to put their radiology scans on the lab order next to the lab tests,
    /// so X-rays and scans showed on the Laboratory Workflow. Scans are worked on the Radiology
    /// page from the bill line (ADR-210, ADR-211) and bills no longer send them to the lab. This
    /// takes the scans the lab never touched (still pending collection, no results) off their lab
    /// orders, and an order left with no tests goes too, as a bill edit would do it. Soft delete
    /// only: the rows stay in the database. A scan the lab did start on is left alone. Masters
    /// is migrated before Laboratory; a new hospital has no lab orders and nothing to do.
    /// Down does nothing: the rows can be brought back by SQL if ever needed.
    /// </summary>
    public partial class RemoveRadiologyFromLabOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('masters.diagnostic_services') IS NOT NULL THEN
                        UPDATE laboratory.lab_order_items i
                        SET is_deleted = true, deleted_at = now()
                        FROM masters.diagnostic_services s
                        WHERE s.id = i.service_id
                          AND s.service_type = 'Radiology'
                          AND NOT i.is_deleted
                          AND i.status = 'PendingCollection'
                          AND NOT EXISTS (
                              SELECT 1 FROM laboratory.lab_result_parameters p WHERE p.lab_order_item_id = i.id);

                        UPDATE laboratory.lab_orders o
                        SET is_deleted = true, deleted_at = now()
                        WHERE NOT o.is_deleted
                          AND EXISTS (
                              SELECT 1
                              FROM laboratory.lab_order_items i
                              JOIN masters.diagnostic_services s ON s.id = i.service_id
                              WHERE i.lab_order_id = o.id AND i.is_deleted AND s.service_type = 'Radiology')
                          AND NOT EXISTS (
                              SELECT 1 FROM laboratory.lab_order_items i WHERE i.lab_order_id = o.id AND NOT i.is_deleted);
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
