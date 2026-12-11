using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261211205806_ActivationSourcesAndLockoutNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "lockout_notice_sent_at",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "code_ended_at",
            table: "activation_challenges",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "source",
            table: "activation_challenges",
            type: "character(64)",
            fixedLength: true,
            maxLength: 64,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "lockout_notice_sent_at",
            table: "users");

        migrationBuilder.DropColumn(
            name: "code_ended_at",
            table: "activation_challenges");

        migrationBuilder.DropColumn(
            name: "source",
            table: "activation_challenges");
    }
}
