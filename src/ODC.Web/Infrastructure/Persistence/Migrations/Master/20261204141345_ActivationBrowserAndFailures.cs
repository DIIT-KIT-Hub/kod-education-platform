using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Master;

/// <inheritdoc />
public partial class _20261204141345_ActivationBrowserAndFailures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "activation_failures",
            table: "users",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "verified_browser",
            table: "activation_challenges",
            type: "character(64)",
            fixedLength: true,
            maxLength: 64,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "activation_failures",
            table: "users");

        migrationBuilder.DropColumn(
            name: "verified_browser",
            table: "activation_challenges");
    }
}
