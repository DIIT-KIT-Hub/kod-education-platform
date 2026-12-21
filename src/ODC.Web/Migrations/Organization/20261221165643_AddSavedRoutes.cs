using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261221165643_AddSavedRoutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "saved_routes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_shared = table.Column<bool>(type: "boolean", nullable: false),
                signing_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_routes", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_routes_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "saved_route_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_route_signers", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_route_signers_saved_routes_route_id",
                    column: x => x.route_id,
                    principalTable: "saved_routes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_route_signers_route_id_order",
            table: "saved_route_signers",
            columns: new[] { "route_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_routes_name_shared",
            table: "saved_routes",
            column: "name",
            unique: true,
            filter: "is_shared");

        migrationBuilder.CreateIndex(
            name: "ix_saved_routes_owner_id_name_personal",
            table: "saved_routes",
            columns: new[] { "owner_id", "name" },
            unique: true,
            filter: "NOT is_shared");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "saved_route_signers");

        migrationBuilder.DropTable(
            name: "saved_routes");
    }
}
