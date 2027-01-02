using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20270102091945_EuropeanInvitedSigners : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_signed_files_check",
            table: "signed_files");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_check",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_key_media",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_invited_signers_identity",
            table: "document_invited_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_annulled_signatures_check",
            table: "annulled_signatures");

        migrationBuilder.AddColumn<string>(
            name: "european_identifier",
            table: "document_invited_signers",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_signed_files_check",
            table: "signed_files",
            sql: "\"check\" IN ('Server', 'Library', 'European')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_check",
            table: "document_signatures",
            sql: "\"check\" IN ('Server', 'Library', 'European')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_key_media",
            table: "document_signatures",
            sql: "\"key_media\" IN ('File', 'Cloud', 'External')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_invited_signers_european_identifier",
            table: "document_invited_signers",
            sql: "european_identifier ~ '^[A-Za-z0-9 ''()+,./:=?-]{2,64}$'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_invited_signers_identity",
            table: "document_invited_signers",
            sql: "CASE WHEN european_identifier IS NULL THEN tax_number IS NOT NULL OR edrpou IS NOT NULL ELSE tax_number IS NULL AND edrpou IS NULL END");

        migrationBuilder.AddCheckConstraint(
            name: "ck_annulled_signatures_check",
            table: "annulled_signatures",
            sql: "\"check\" IN ('Server', 'Library', 'European')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_signed_files_check",
            table: "signed_files");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_check",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signatures_key_media",
            table: "document_signatures");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_invited_signers_european_identifier",
            table: "document_invited_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_invited_signers_identity",
            table: "document_invited_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_annulled_signatures_check",
            table: "annulled_signatures");

        migrationBuilder.DropColumn(
            name: "european_identifier",
            table: "document_invited_signers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_signed_files_check",
            table: "signed_files",
            sql: "\"check\" IN ('Server', 'Library')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_check",
            table: "document_signatures",
            sql: "\"check\" IN ('Server', 'Library')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signatures_key_media",
            table: "document_signatures",
            sql: "\"key_media\" IN ('File', 'Cloud')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_invited_signers_identity",
            table: "document_invited_signers",
            sql: "tax_number IS NOT NULL OR edrpou IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_annulled_signatures_check",
            table: "annulled_signatures",
            sql: "\"check\" IN ('Server', 'Library')");
    }
}
