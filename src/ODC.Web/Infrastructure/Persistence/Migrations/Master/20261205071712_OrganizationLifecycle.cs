using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Master;

/// <inheritdoc />
public partial class _20261205071712_OrganizationLifecycle : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "pending_app_password",
            table: "organizations",
            type: "character varying(1024)",
            maxLength: 1024,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "pending_owner_password",
            table: "organizations",
            type: "character varying(1024)",
            maxLength: 1024,
            nullable: true);

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "organizations",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "pending_app_password",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "pending_owner_password",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "organizations");
    }
}
