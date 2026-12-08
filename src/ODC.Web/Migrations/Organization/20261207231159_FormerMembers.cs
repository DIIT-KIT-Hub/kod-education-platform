using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// Remembers when a person left the organization and when a signer was put on a route (review R2-T01): a person who
/// left sees only the routes they were put on afterwards. Existing signers count as admitted long ago.
/// </summary>
public partial class _20261207231159_FormerMembers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "left_at",
            table: "members",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "admitted_at",
            table: "document_signers",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "left_at",
            table: "members");

        migrationBuilder.DropColumn(
            name: "admitted_at",
            table: "document_signers");
    }
}
