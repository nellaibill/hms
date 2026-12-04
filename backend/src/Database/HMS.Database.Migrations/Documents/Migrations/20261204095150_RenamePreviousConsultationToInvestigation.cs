using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Documents.Migrations
{
    /// <summary>
    /// ADR-179: the OPD consultation's "Upload Previous Consultation Form" became "Upload
    /// Investigations", and the DocumentType member PreviousConsultation was renamed Investigation
    /// (same number, 10). The column stores the member's name, so this rewrites the rows already
    /// saved under the old name. Data only, no schema change; a database with no such rows is
    /// left as it is.
    /// </summary>
    public partial class RenamePreviousConsultationToInvestigation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE documents.documents
                SET document_type = 'Investigation'
                WHERE document_type = 'PreviousConsultation';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE documents.documents
                SET document_type = 'PreviousConsultation'
                WHERE document_type = 'Investigation';
                """);
        }
    }
}
