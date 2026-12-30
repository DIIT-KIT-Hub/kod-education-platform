using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261229193707_BackgroundJobs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_category",
            table: "notification_preferences");

        migrationBuilder.AddCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations",
            sql: "\"area\" IN ('Chats', 'Documents', 'Requests', 'Jobs')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_category",
            table: "notification_preferences",
            sql: "\"category\" IN ('DocumentsAction', 'DocumentsProgress', 'Chats', 'News', 'Requests', 'Exchange')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_preferences_category",
            table: "notification_preferences");

        migrationBuilder.AddCheckConstraint(
            name: "ck_storage_reservations_area",
            table: "storage_reservations",
            sql: "\"area\" IN ('Chats', 'Documents', 'Requests')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_preferences_category",
            table: "notification_preferences",
            sql: "\"category\" IN ('DocumentsAction', 'DocumentsProgress', 'Chats', 'News', 'Requests')");
    }
}
