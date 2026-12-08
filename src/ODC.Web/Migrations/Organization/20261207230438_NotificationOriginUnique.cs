using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261207230438_NotificationOriginUnique : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_notifications_origin_id",
            table: "notifications");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_dead_at",
            table: "outbox_messages",
            column: "dead_at",
            filter: "dead_at IS NOT NULL");

        // A second delivery that raced the first before the index existed may have left a duplicate: keep the first.
        migrationBuilder.Sql(
            """
            DELETE FROM notifications n
            USING notifications d
            WHERE n.origin_id IS NOT NULL
              AND n.origin_id = d.origin_id
              AND n.user_id = d.user_id
              AND n.kind = d.kind
              AND n.id > d.id;
            """);

        migrationBuilder.CreateIndex(
            name: "ix_notifications_origin_id_user_id_kind",
            table: "notifications",
            columns: new[] { "origin_id", "user_id", "kind" },
            unique: true,
            filter: "origin_id IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_outbox_messages_dead_at",
            table: "outbox_messages");

        migrationBuilder.DropIndex(
            name: "ix_notifications_origin_id_user_id_kind",
            table: "notifications");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_origin_id",
            table: "notifications",
            column: "origin_id",
            filter: "origin_id IS NOT NULL");
    }
}
