using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261226150823_StorageSweepsAndExternalDeadlineNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "external_deadline_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_deadline_notices", x => x.id);
                table.CheckConstraint("ck_external_deadline_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_external_deadline_notices_invited_signer_invited_signer_id",
                    column: x => x.invited_signer_id,
                    principalTable: "document_invited_signers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "storage_sweeps",
            columns: table => new
            {
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                last_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_storage_sweeps", x => x.kind);
            });

        migrationBuilder.CreateIndex(
            name: "ix_external_deadline_notices_invited_signer_id_day",
            table: "external_deadline_notices",
            columns: new[] { "invited_signer_id", "day" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "external_deadline_notices");

        migrationBuilder.DropTable(
            name: "storage_sweeps");
    }
}
