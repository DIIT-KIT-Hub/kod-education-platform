using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261207224151_SignedFileReservations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "remove_after",
            table: "signed_files",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "signed_file_reservations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_file_reservations", x => x.id);
                table.ForeignKey(
                    name: "fk_signed_file_reservations_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_remove_after",
            table: "signed_files",
            column: "remove_after",
            filter: "remove_after IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_reservations_expires_at",
            table: "signed_file_reservations",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_reservations_owner_id",
            table: "signed_file_reservations",
            column: "owner_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "signed_file_reservations");

        migrationBuilder.DropIndex(
            name: "ix_signed_files_remove_after",
            table: "signed_files");

        migrationBuilder.DropColumn(
            name: "remove_after",
            table: "signed_files");
    }
}
