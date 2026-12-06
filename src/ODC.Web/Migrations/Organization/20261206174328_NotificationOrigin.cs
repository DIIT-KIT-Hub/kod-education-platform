using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261206174328_NotificationOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "origin_id",
            table: "notifications",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_notifications_origin_id",
            table: "notifications",
            column: "origin_id",
            filter: "origin_id IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_notifications_origin_id",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "origin_id",
            table: "notifications");
    }
}
