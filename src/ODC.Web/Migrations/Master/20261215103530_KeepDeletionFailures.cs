using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// Why the last attempt of an organization's deletion failed and when (review R5-V05): <c>organizations.deletion_error</c>
/// and <c>deletion_failed_at</c>, shown on the organization's card while it is being deleted.
/// </summary>
public partial class _20261215103530_KeepDeletionFailures : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "deletion_error",
            table: "organizations",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deletion_failed_at",
            table: "organizations",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "deletion_error",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "deletion_failed_at",
            table: "organizations");
    }
}
