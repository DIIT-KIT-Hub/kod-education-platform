using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261227172202_MaintenanceWindows : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "maintenance_windows",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                announced_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_automatically = table.Column<bool>(type: "boolean", nullable: false),
                message_uk = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                message_en = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account. Null: the operator's command"),
                start_noted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account. Null: the operator's command or the clock"),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                is_open = table.Column<bool>(type: "boolean", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_maintenance_windows", x => x.id);
                table.CheckConstraint("ck_maintenance_windows_ended", "is_open = (ended_at IS NULL) AND is_open = (outcome IS NULL)");
                table.CheckConstraint("ck_maintenance_windows_mode", "\"mode\" IN ('ReadOnly', 'Full')");
                table.CheckConstraint("ck_maintenance_windows_outcome", "\"outcome\" IN ('Completed', 'Cancelled')");
                table.CheckConstraint("ck_maintenance_windows_times", "ends_at > starts_at AND announced_from <= starts_at");
            });

        migrationBuilder.CreateIndex(
            name: "ix_maintenance_windows_open",
            table: "maintenance_windows",
            column: "is_open",
            unique: true,
            filter: "is_open");

        migrationBuilder.CreateIndex(
            name: "ix_maintenance_windows_starts_at_id",
            table: "maintenance_windows",
            columns: new[] { "starts_at", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "maintenance_windows");
    }
}
