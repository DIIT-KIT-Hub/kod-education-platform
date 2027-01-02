using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20270102034416_EuropeanChecksOfImportedDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "european_check",
            table: "document_imported_signatures",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "european_indication",
            table: "document_imported_signatures",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "european_level",
            table: "document_imported_signatures",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "european_qualification",
            table: "document_imported_signatures",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "european_signed_at",
            table: "document_imported_signatures",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "european_sub_indication",
            table: "document_imported_signatures",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "european_time_source",
            table: "document_imported_signatures",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "document_import_reports",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                import_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                made_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lists_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_import_reports", x => x.id);
                table.CheckConstraint("ck_document_import_reports_kind", "\"kind\" IN ('Etsi', 'Pdf')");
                table.ForeignKey(
                    name: "fk_document_import_reports_document_imports_import_id",
                    column: x => x.import_id,
                    principalTable: "document_imports",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_imported_signatures_european",
            table: "document_imported_signatures",
            sql: "(european_check IS NOT DISTINCT FROM 'Made') = (european_indication IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_imported_signatures_european_check",
            table: "document_imported_signatures",
            sql: "\"european_check\" IN ('NotMade', 'Made')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_imported_signatures_european_time_source",
            table: "document_imported_signatures",
            sql: "\"european_time_source\" IN ('None', 'TimeStamp', 'SignatureAttribute')");

        migrationBuilder.CreateIndex(
            name: "ix_document_import_reports_import_id_kind",
            table: "document_import_reports",
            columns: new[] { "import_id", "kind" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "document_import_reports");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_imported_signatures_european",
            table: "document_imported_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_imported_signatures_european_check",
            table: "document_imported_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_imported_signatures_european_time_source",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_check",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_indication",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_level",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_qualification",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_signed_at",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_sub_indication",
            table: "document_imported_signatures");

        migrationBuilder.DropColumn(
            name: "european_time_source",
            table: "document_imported_signatures");
    }
}
