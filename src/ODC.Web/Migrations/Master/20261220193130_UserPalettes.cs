using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261220193130_UserPalettes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "user_palettes",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                theme = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                accent = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                background = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                surface = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                text_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_palettes", x => new { x.user_id, x.theme });
                table.ForeignKey(
                    name: "fk_user_palettes_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "user_palettes");
    }
}
