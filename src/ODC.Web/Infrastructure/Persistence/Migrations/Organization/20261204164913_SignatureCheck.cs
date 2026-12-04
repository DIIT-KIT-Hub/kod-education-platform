using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Organization;

/// <inheritdoc />
public partial class _20261204164913_SignatureCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Signatures received before the server verified them were checked in the signer's browser only.
        migrationBuilder.AddColumn<int>(
            name: "check",
            table: "document_signatures",
            type: "integer",
            nullable: false,
            defaultValue: 1);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "check",
            table: "document_signatures");
    }
}
