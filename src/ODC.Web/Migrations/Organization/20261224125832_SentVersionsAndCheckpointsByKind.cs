using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261224125832_SentVersionsAndCheckpointsByKind : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_audit_checkpoints_sequence",
            table: "audit_checkpoints");

        migrationBuilder.CreateTable(
            name: "document_sent_versions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                signing_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_versions", x => x.id);
                table.CheckConstraint("ck_document_sent_versions_kind", "\"kind\" IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other')");
                table.CheckConstraint("ck_document_sent_versions_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_document_sent_versions_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_document_sent_versions_signing_mode", "\"signing_mode\" IN ('Parallel', 'Sequential')");
                table.ForeignKey(
                    name: "fk_document_sent_versions_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_sent_versions_organization_units_organization_unit",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_signers", x => x.id);
                table.CheckConstraint("ck_document_sent_version_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected')");
                table.ForeignKey(
                    name: "fk_document_sent_version_signers_document_sent_versions_sent_v",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_sent_version_signers_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_kind_sequence",
            table: "audit_checkpoints",
            columns: new[] { "kind", "sequence" });

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_sent_version_id_order",
            table: "document_sent_version_signers",
            columns: new[] { "sent_version_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_user_id",
            table: "document_sent_version_signers",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_document_id",
            table: "document_sent_versions",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_organization_unit_id",
            table: "document_sent_versions",
            column: "organization_unit_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "document_sent_version_signers");

        migrationBuilder.DropTable(
            name: "document_sent_versions");

        migrationBuilder.DropIndex(
            name: "ix_audit_checkpoints_kind_sequence",
            table: "audit_checkpoints");

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_sequence",
            table: "audit_checkpoints",
            column: "sequence");
    }
}
