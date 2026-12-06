using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Infrastructure.Persistence.Migrations.Organization;

/// <inheritdoc />
public partial class _20261206092403_AuditChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "changes",
            table: "audit_entries",
            type: "jsonb",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "changes",
            table: "audit_entries");
    }
}
