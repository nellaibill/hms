using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Patients.Migrations
{
    /// <summary>
    /// ADR-187: new patient registrations start at UHID 41001 (40001 before). Moves the UHID
    /// sequence forward to 41001 only where the next number is still below it; never backwards,
    /// since a hospital already past 41001 would otherwise be handed UHIDs it has already used.
    /// The scaffolded RestartSequence would do exactly that, so it's replaced with this.
    /// </summary>
    public partial class StartRegisteredUhidAt41001 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // START WITH only records the new start; setval moves the next number, and only
            // when it is below 41001.
            migrationBuilder.Sql("ALTER SEQUENCE patients.uhid_seq START WITH 41001;");
            migrationBuilder.Sql("""
                SELECT setval('patients.uhid_seq', 41001, false)
                 WHERE (SELECT CASE WHEN is_called THEN last_value + 1 ELSE last_value END
                          FROM patients.uhid_seq) < 41001;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only the recorded start goes back. The next number is left where it is: moving it
            // back could hand out UHIDs that are already in use.
            migrationBuilder.Sql("ALTER SEQUENCE patients.uhid_seq START WITH 40001;");
        }
    }
}
