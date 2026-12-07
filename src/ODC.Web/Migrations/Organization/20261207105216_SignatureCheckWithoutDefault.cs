using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// <c>SignatureCheck</c> has no zero member any more (review R3-N05): the stored values move up by one (Server 0 → 1,
/// Library 1 → 2), so a value nobody set never reads as verified by the server.
/// </summary>
public partial class _20261207105216_SignatureCheckWithoutDefault : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""UPDATE document_signatures SET "check" = "check" + 1;""");
        migrationBuilder.Sql("""UPDATE annulled_signatures SET "check" = "check" + 1;""");
        migrationBuilder.Sql("""UPDATE signed_files SET "check" = "check" + 1 WHERE "check" IS NOT NULL;""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""UPDATE document_signatures SET "check" = "check" - 1;""");
        migrationBuilder.Sql("""UPDATE annulled_signatures SET "check" = "check" - 1;""");
        migrationBuilder.Sql("""UPDATE signed_files SET "check" = "check" - 1 WHERE "check" IS NOT NULL;""");
    }
}
