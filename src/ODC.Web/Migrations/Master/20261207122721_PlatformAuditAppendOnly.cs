using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// Makes the platform's audit trail append-only (review M16): a trigger refuses every update, deletion and truncation of
/// <c>audit_entries</c> in the master database, whose account serves the requests (the organizations' trails are kept so
/// by the privileges of their application roles). Only the owner of the table can take the trigger away again.
/// </summary>
public partial class _20261207122721_PlatformAuditAppendOnly : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'audit_entries is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            CREATE TRIGGER audit_entries_append_only BEFORE UPDATE OR DELETE ON audit_entries
                FOR EACH ROW EXECUTE FUNCTION audit_entries_append_only();
            CREATE TRIGGER audit_entries_no_truncate BEFORE TRUNCATE ON audit_entries
                FOR EACH STATEMENT EXECUTE FUNCTION audit_entries_append_only();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER audit_entries_no_truncate ON audit_entries;
            DROP TRIGGER audit_entries_append_only ON audit_entries;
            DROP FUNCTION audit_entries_append_only();
            """);
    }
}
