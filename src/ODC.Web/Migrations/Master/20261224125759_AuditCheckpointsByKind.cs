using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261224125759_AuditCheckpointsByKind : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_audit_checkpoints_sequence",
            table: "audit_checkpoints");

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_kind_sequence",
            table: "audit_checkpoints",
            columns: new[] { "kind", "sequence" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_audit_checkpoints_kind_sequence",
            table: "audit_checkpoints");

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_sequence",
            table: "audit_checkpoints",
            column: "sequence");
    }
}
