using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261226090035_MemberRepairQueueAndSettingsRevision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "notification_settings",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "member_repairs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Null: every organization of the account"),
                revision = table.Column<long>(type: "bigint", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_member_repairs", x => x.id);
                table.ForeignKey(
                    name: "fk_member_repairs_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_member_repairs_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_next_attempt_at",
            table: "member_repairs",
            column: "next_attempt_at");

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_organization_id",
            table: "member_repairs",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_user_id_organization_id",
            table: "member_repairs",
            columns: new[] { "user_id", "organization_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "member_repairs");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "notification_settings");
    }
}
