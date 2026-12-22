using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// The trace context in the database of every organization: the audit trail keeps the trace identifier of the request that wrote an entry
/// (indexed, to find every entry of one request) and its user agent; an outbox message keeps the <c>traceparent</c> of the
/// change that raised it, so its delivery continues that trace.
/// </summary>
public partial class _20261222085047_TraceContext : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "trace_parent",
            table: "outbox_messages",
            type: "character varying(55)",
            maxLength: 55,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "trace_id",
            table: "audit_entries",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true,
            collation: "C");

        migrationBuilder.AddColumn<string>(
            name: "user_agent",
            table: "audit_entries",
            type: "character varying(512)",
            maxLength: 512,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_trace_id",
            table: "audit_entries",
            column: "trace_id",
            filter: "trace_id IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_audit_entries_trace_id",
            table: "audit_entries");

        migrationBuilder.DropColumn(
            name: "trace_parent",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "trace_id",
            table: "audit_entries");

        migrationBuilder.DropColumn(
            name: "user_agent",
            table: "audit_entries");
    }
}
