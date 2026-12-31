using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261231101902_JobRequestSeal : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "request_seal",
            table: "background_jobs",
            type: "text",
            nullable: true,
            comment: "What the request with this key asked for: a digest sealed with Data Protection");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "request_seal",
            table: "background_jobs");
    }
}
