using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// The evidence of the confirmed taxpayer numbers (review R2-W02): <c>tax_number_confirmations</c> keeps the statement
/// each owner signed and the signature, with the certificate's issuer and serial number.
/// </summary>
public partial class _20261213184848_KeepTaxNumberConfirmations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tax_number_confirmations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tax_number_confirmations", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tax_number_confirmations_user_id",
            table: "tax_number_confirmations",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tax_number_confirmations");
    }
}
