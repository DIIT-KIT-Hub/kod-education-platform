using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261207180806_RouteSignatureProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "signature_format",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "CAdES");

        migrationBuilder.AddColumn<string>(
            name: "signature_level",
            table: "documents",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "B-LT");

        migrationBuilder.AddColumn<string>(
            name: "signature_packaging",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Detached");

        // A document signed before keeps the format, packaging and level of its first signature.
        migrationBuilder.Sql("""
            UPDATE documents AS d
            SET signature_format = s.format,
                signature_packaging = s.packaging,
                signature_level = CASE WHEN s.level IN ('B-B', 'B-T', 'B-LT', 'B-LTA') THEN s.level ELSE 'B-LT' END
            FROM (
                SELECT DISTINCT ON (document_id) document_id, format, packaging, level
                FROM document_signatures
                ORDER BY document_id, created_at, id
            ) AS s
            WHERE s.document_id = d.id;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "signature_format",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signature_level",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signature_packaging",
            table: "documents");
    }
}
