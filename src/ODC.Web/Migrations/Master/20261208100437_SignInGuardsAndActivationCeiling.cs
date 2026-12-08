using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261208100437_SignInGuardsAndActivationCeiling : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "activation_blocked",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "for_other_browser",
            table: "activation_challenges",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "sign_in_guards",
            columns: table => new
            {
                key = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                window_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sign_in_guards", x => x.key);
            });

        migrationBuilder.CreateTable(
            name: "two_factor_redemptions",
            columns: table => new
            {
                token_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                held_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_two_factor_redemptions", x => x.token_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_sign_in_guards_window_ends_at",
            table: "sign_in_guards",
            column: "window_ends_at");

        migrationBuilder.CreateIndex(
            name: "ix_two_factor_redemptions_expires_at",
            table: "two_factor_redemptions",
            column: "expires_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "sign_in_guards");

        migrationBuilder.DropTable(
            name: "two_factor_redemptions");

        migrationBuilder.DropColumn(
            name: "activation_blocked",
            table: "users");

        migrationBuilder.DropColumn(
            name: "for_other_browser",
            table: "activation_challenges");
    }
}
