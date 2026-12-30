using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261230100853_ExportLanes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs");

        migrationBuilder.DropIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs");

        migrationBuilder.AddColumn<string>(
            name: "lane",
            table: "background_jobs",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "seen_at",
            table: "background_jobs",
            type: "timestamp with time zone",
            nullable: true);

        // What the queue holds goes on in the lane of its direction. Whatever ended before the menu counted it is not news.
        migrationBuilder.Sql("""
            UPDATE background_jobs
            SET lane = CASE direction WHEN 'Import' THEN 'Imports' ELSE 'Exports' END,
                seen_at = CASE WHEN state IN ('Succeeded', 'Failed', 'AwaitingConfirmation') THEN now() END
            """);

        migrationBuilder.AlterColumn<string>(
            name: "lane",
            table: "background_jobs",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(16)",
            oldMaxLength: 16,
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs",
            columns: new[] { "lane", "next_attempt_at", "id" },
            filter: "state = 'Queued'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs",
            column: "lane",
            unique: true,
            filter: "state = 'Running'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_background_jobs_lane",
            table: "background_jobs",
            sql: "\"lane\" IN ('Exports', 'Imports', 'LargeExports')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_background_jobs_lanes",
            table: "background_jobs",
            sql: "(direction = 'Import') = (lane = 'Imports')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs");

        migrationBuilder.DropIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs");

        migrationBuilder.DropCheckConstraint(
            name: "ck_background_jobs_lane",
            table: "background_jobs");

        migrationBuilder.DropCheckConstraint(
            name: "ck_background_jobs_lanes",
            table: "background_jobs");

        migrationBuilder.DropColumn(
            name: "lane",
            table: "background_jobs");

        migrationBuilder.DropColumn(
            name: "seen_at",
            table: "background_jobs");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs",
            columns: new[] { "direction", "next_attempt_at", "id" },
            filter: "state = 'Queued'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs",
            column: "direction",
            unique: true,
            filter: "state = 'Running'");
    }
}
