using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// Makes the role names unique (review I8.3). Roles that two requests saved with one name before keep the name on the
/// predefined one (else the first by identifier); the others get their code after the name.
/// </summary>
public partial class _20261207231153_UniqueRoleNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE roles AS r
            SET name = left(r.name || ' (' || r.code || ')', 128),
                normalized_name = left(r.normalized_name || ' (' || upper(r.code) || ')', 128)
            WHERE EXISTS (
                SELECT 1 FROM roles AS o
                WHERE o.normalized_name = r.normalized_name
                  AND o.id <> r.id
                  AND (o.is_system > r.is_system OR (o.is_system = r.is_system AND o.id < r.id)));
            """);

        migrationBuilder.DropIndex(
            name: "ix_roles_normalized_name",
            table: "roles");

        migrationBuilder.CreateIndex(
            name: "ix_roles_normalized_name",
            table: "roles",
            column: "normalized_name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_roles_normalized_name",
            table: "roles");

        migrationBuilder.CreateIndex(
            name: "ix_roles_normalized_name",
            table: "roles",
            column: "normalized_name");
    }
}
