using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20270102020039_LongTermCopiesOfXadesAndAsic : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_long_term_copies_form",
            table: "long_term_copies");

        migrationBuilder.AddCheckConstraint(
            name: "ck_long_term_copies_form",
            table: "long_term_copies",
            sql: "\"form\" IN ('PadesDocumentTimeStamp', 'CadesArchiveV3', 'XadesArchiveTimeStamp', 'AsicXadesArchiveTimeStamp', 'AsicCadesArchiveV3')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_long_term_copies_form",
            table: "long_term_copies");

        migrationBuilder.AddCheckConstraint(
            name: "ck_long_term_copies_form",
            table: "long_term_copies",
            sql: "\"form\" IN ('PadesDocumentTimeStamp', 'CadesArchiveV3')");
    }
}
