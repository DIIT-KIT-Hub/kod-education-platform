using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261206201534_ParticipationAdmitted : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The participations written so far were admissions or reads of the news of the whole cabinet; they keep the
        // powers they had (a signer or a chat member must not lose their documents), new reads grant none.
        migrationBuilder.AddColumn<bool>(
            name: "admitted",
            table: "participations",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "admitted",
            table: "participations");
    }
}
