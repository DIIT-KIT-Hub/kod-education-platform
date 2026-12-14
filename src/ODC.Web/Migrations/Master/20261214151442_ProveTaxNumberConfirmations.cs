using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// The confirmations of the taxpayer numbers made provable (review R2-W03): every statement confirms once — the SHA-256
/// of each kept statement in <c>tax_number_confirmations.statement_hash</c>, unique (a statement a replay kept twice
/// keeps the digest on its first row only) —, and an account whose number stands confirmed without a kept statement (it
/// was bound before the evidence was kept, by any signature before review R2-V01) is unconfirmed again, so its owner
/// signs the cabinet's statement.
/// </summary>
public partial class _20261214151442_ProveTaxNumberConfirmations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "statement_hash",
            table: "tax_number_confirmations",
            type: "bytea",
            nullable: true);

        // The first row of each statement keeps its digest; a later copy of it (a replay before this change) none.
        migrationBuilder.Sql(
            """
            UPDATE tax_number_confirmations AS c
            SET statement_hash = sha256(c.statement)
            WHERE c.id IN (
                SELECT DISTINCT ON (sha256(statement)) id
                FROM tax_number_confirmations
                ORDER BY sha256(statement), confirmed_at, id);
            """);

        migrationBuilder.CreateIndex(
            name: "ix_tax_number_confirmations_statement_hash",
            table: "tax_number_confirmations",
            column: "statement_hash",
            unique: true);

        // A number confirmed without a kept statement proves nothing: its owner signs the statement again.
        migrationBuilder.Sql(
            """
            UPDATE users
            SET tax_number_confirmed_at = NULL
            WHERE tax_number_confirmed_at IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM tax_number_confirmations AS c WHERE c.user_id = users.id);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_tax_number_confirmations_statement_hash",
            table: "tax_number_confirmations");

        migrationBuilder.DropColumn(
            name: "statement_hash",
            table: "tax_number_confirmations");
    }
}
