using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// Keeps the administrator's choice of the root unit and the progress of a creation that runs in the background
/// (reviews I8.1 and I7.7).
/// </summary>
public partial class _20261207234322_OrganizationCreationProgress : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "creation_step",
            table: "organizations",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "requested_by",
            table: "organizations",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "root_sort_order",
            table: "organizations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "root_type_id",
            table: "organizations",
            type: "uuid",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "creation_step",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "requested_by",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "root_sort_order",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "root_type_id",
            table: "organizations");
    }
}
