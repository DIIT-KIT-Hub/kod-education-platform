using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261210132638_OrderOutboxBatches : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "batch",
            table: "outbox_messages",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<bool>(
            name: "goes_first",
            table: "outbox_messages",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        // Every message written before is a batch of its own, and an admission still goes first (review R4-Q01).
        migrationBuilder.Sql("""
            UPDATE outbox_messages SET batch = id;
            UPDATE outbox_messages SET goes_first = TRUE WHERE type = 'organizations.guests-admitted';
            """);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_batch",
            table: "outbox_messages",
            column: "batch",
            filter: "goes_first AND processed_at IS NULL AND dead_at IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_outbox_messages_batch",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "batch",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "goes_first",
            table: "outbox_messages");
    }
}
