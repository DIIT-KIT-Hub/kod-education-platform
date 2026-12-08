using Microsoft.EntityFrameworkCore.Migrations;
using ODC.Platform.Infrastructure.Tenancy.Databases;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261207234759_AuditTrailArchive : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The trail stays append-only; a deletion passes only for rows older than the moment of an archiving entry the
        // same transaction wrote (the operator's audit-archive, AuditArchives).
        migrationBuilder.Sql(AuditArchives.AppendOnlySql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'audit_entries is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            """);
    }
}
