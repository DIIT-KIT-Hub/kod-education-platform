using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// Names the levels of CAdES as Дія does (CAdES-BES, -T, -C, -X Long, -X Long with the CA's data): the routes and
/// signatures of CAdES and ASiC-S kept a baseline level (B-B, B-T, B-LT, B-LTA) that now names XAdES and PAdES only.
/// ASiC-E keeps its baseline level: the browser put XAdES inside it.
/// </summary>
public partial class _20261208212023_DiiaSignatureLevels : Migration
{
    /// <summary>The tables with their format and level columns.</summary>
    private static readonly (string Table, string Format, string Level)[] Columns =
    [
        ("documents", "signature_format", "signature_level"),
        ("document_signatures", "format", "level"),
        ("annulled_signatures", "format", "level"),
        ("signed_files", "format", "level"),
    ];

    /// <summary>The baseline levels and the CAdES levels they become.</summary>
    private static readonly (string Baseline, string Cades)[] Levels =
    [
        ("B-B", "BES"),
        ("B-T", "T"),
        ("B-LT", "XL"),
        ("B-LTA", "XL-CSK"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A document begins as CAdES, so its level begins as the CAdES default.
        migrationBuilder.AlterColumn<string>(
            name: "signature_level",
            table: "documents",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "XL-CSK",
            oldClrType: typeof(string),
            oldType: "character varying(8)",
            oldMaxLength: 8,
            oldDefaultValue: "B-LT");
        Rename(migrationBuilder, toCades: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        Rename(migrationBuilder, toCades: false);
        migrationBuilder.AlterColumn<string>(
            name: "signature_level",
            table: "documents",
            type: "character varying(8)",
            maxLength: 8,
            nullable: false,
            defaultValue: "B-LT",
            oldClrType: typeof(string),
            oldType: "character varying(8)",
            oldMaxLength: 8,
            oldDefaultValue: "XL-CSK");
    }

    /// <summary>Renames the levels of CAdES and ASiC-S rows one way or the other.</summary>
    /// <param name="migrationBuilder">The builder of the migration.</param>
    /// <param name="toCades">Whether baseline levels become CAdES levels (else the reverse).</param>
    private static void Rename(MigrationBuilder migrationBuilder, bool toCades)
    {
        var cases = string.Join(
            " ",
            Levels.Select(l => toCades ? $"WHEN '{l.Baseline}' THEN '{l.Cades}'" : $"WHEN '{l.Cades}' THEN '{l.Baseline}'"));
        var from = string.Join(", ", Levels.Select(l => $"'{(toCades ? l.Baseline : l.Cades)}'"));
        foreach (var (table, format, level) in Columns)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE {table} SET {level} = CASE {level} {cases} END
                WHERE {format} IN ('CAdES', 'AsicS') AND {level} IN ({from});
                """);
        }
    }
}
