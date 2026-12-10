using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261210130550_ConfirmTaxNumbersBySignature : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_users_tax_number",
            table: "users");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "tax_number_confirmed_at",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_confirmed_tax_number",
            table: "users",
            column: "tax_number",
            unique: true,
            filter: "tax_number_confirmed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_users_tax_number",
            table: "users",
            column: "tax_number");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_users_confirmed_tax_number",
            table: "users");

        migrationBuilder.DropIndex(
            name: "ix_users_tax_number",
            table: "users");

        migrationBuilder.DropColumn(
            name: "tax_number_confirmed_at",
            table: "users");

        migrationBuilder.CreateIndex(
            name: "ix_users_tax_number",
            table: "users",
            column: "tax_number",
            unique: true);
    }
}
