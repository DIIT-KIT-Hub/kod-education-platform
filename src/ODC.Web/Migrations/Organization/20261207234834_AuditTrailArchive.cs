using Microsoft.EntityFrameworkCore.Migrations;
using ODC.Platform.Infrastructure.Tenancy.Databases;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261207234834_AuditTrailArchive : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // An organization's trail was append-only only for its application role (privileges); the trigger makes it so
        // for its owner too, except for the rows an archiving entry of the same transaction covers (AuditArchives).
        migrationBuilder.Sql(AuditArchives.AppendOnlySql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;
            DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;
            DROP FUNCTION IF EXISTS audit_entries_append_only();
            """);
    }
}
