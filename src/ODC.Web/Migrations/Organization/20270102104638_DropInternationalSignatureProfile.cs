using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20270102104638_DropInternationalSignatureProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "saved_routes");

        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signature_international",
            table: "document_sent_versions");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "saved_routes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "documents",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "signature_international",
            table: "document_sent_versions",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}
