using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// The index of the signed files by owner carries their sizes (<c>INCLUDE (total_size)</c>, review R4-Q07): the quotas of
/// the file signing tool sum them from the index instead of reading every row.
/// </summary>
public partial class _20261214151454_CoverSignedFileSizes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files");

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files",
            columns: new[] { "owner_id", "created_at" })
            .Annotation("Npgsql:IndexInclude", new[] { "total_size" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files");

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files",
            columns: new[] { "owner_id", "created_at" });
    }
}
