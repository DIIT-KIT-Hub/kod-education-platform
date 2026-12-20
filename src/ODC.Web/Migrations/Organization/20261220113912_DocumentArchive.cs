using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261220113912_DocumentArchive : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "archived_from",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        // The documents archived before: the state is read from the route (a declined signature, every signature made,
        // else the draft that keeps annulled signatures).
        migrationBuilder.Sql("""
            UPDATE documents AS d
            SET archived_from = CASE
                WHEN EXISTS (SELECT 1 FROM document_signers AS s WHERE s.document_id = d.id AND s.status = 'Rejected') THEN 'Rejected'
                WHEN EXISTS (SELECT 1 FROM document_signers AS s WHERE s.document_id = d.id)
                    AND NOT EXISTS (SELECT 1 FROM document_signers AS s WHERE s.document_id = d.id AND s.status <> 'Signed') THEN 'Signed'
                ELSE 'Draft'
            END
            WHERE d.status = 'Archived';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "archived_from",
            table: "documents");
    }
}
