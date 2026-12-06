using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261206163404_SignedFiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "signed_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                title = table.Column<string>(type: "citext", maxLength: 500, nullable: false),
                file_count = table.Column<int>(type: "integer", nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                check = table.Column<int>(type: "integer", nullable: true),
                unverified = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                total_size = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_files", x => x.id);
                table.ForeignKey(
                    name: "fk_signed_files_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "signed_file_originals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                signed_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_file_originals", x => x.id);
                table.ForeignKey(
                    name: "fk_signed_file_originals_signed_files_signed_file_id",
                    column: x => x.signed_file_id,
                    principalTable: "signed_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_originals_signed_file_id",
            table: "signed_file_originals",
            column: "signed_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files",
            columns: new[] { "owner_id", "created_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "signed_file_originals");

        migrationBuilder.DropTable(
            name: "signed_files");
    }
}
