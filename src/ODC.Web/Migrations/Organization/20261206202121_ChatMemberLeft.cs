using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261206202121_ChatMemberLeft : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "left_at",
            table: "chat_members",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "left_at",
            table: "chat_members");
    }
}
