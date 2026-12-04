using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Organization;

/// <inheritdoc />
public partial class _20261204174204_AnnulledSignatures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "annulled_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                check = table.Column<int>(type: "integer", nullable: false),
                reason = table.Column<int>(type: "integer", nullable: false),
                annulled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                signed_file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                signed_file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                signed_file_size = table.Column<long>(type: "bigint", nullable: false),
                signed_file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_annulled_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_annulled_signatures_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_annulled_signatures_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_document_id",
            table: "annulled_signatures",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_user_id",
            table: "annulled_signatures",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "annulled_signatures");
    }
}
