using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Organization;

/// <inheritdoc />
public partial class _20261205074721_RowVersions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "organization_units",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "news_articles",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "xmin",
            table: "organization_units");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "news_articles");
    }
}
