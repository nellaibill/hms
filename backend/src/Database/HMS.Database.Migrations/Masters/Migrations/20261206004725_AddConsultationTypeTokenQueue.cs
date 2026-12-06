using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Masters.Migrations
{
    /// <inheritdoc />
    public partial class AddConsultationTypeTokenQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "token_queue",
                schema: "masters",
                table: "consultation_types",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Regular");

            // ADR-199: the hospital's existing Priority consultation types ("Doctor's Consultation
            // (In-house) - Priority", short name "Priority") start in the Priority token queue;
            // every other type stays Regular. Either can be changed in Masters afterwards.
            migrationBuilder.Sql(
                """
                UPDATE masters.consultation_types
                SET token_queue = 'Priority'
                WHERE name ILIKE '%priority%' OR short_name ILIKE '%priority%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "token_queue",
                schema: "masters",
                table: "consultation_types");
        }
    }
}
