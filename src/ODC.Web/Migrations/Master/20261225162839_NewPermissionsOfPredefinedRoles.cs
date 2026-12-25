using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261225162839_NewPermissionsOfPredefinedRoles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The permissions the document flow got (registration, resolutions, acquaintance, cases, contracts' counterparties,
        // citizens' appeals, types, import) go to the predefined roles of a cabinet that exists, as a new cabinet gives them:
        // a role is found by its code, which never changes, and one an administrator deleted gets nothing. The roles an
        // organization made itself are left as they are, and so are the seal of the organization, the API keys and the
        // webhooks, which an administrator gives to the people who keep them. The system administrator's role takes every
        // permission at each start. What a role already holds stays (the unique index of a role's permissions).
        migrationBuilder.Sql(
            """
            INSERT INTO role_claims (role_id, claim_type, claim_value)
            SELECT r.id, 'odc:permission', g.permission
            FROM (VALUES
                ('head', 'documents.types'),
                ('head', 'documents.acquaint'),
                ('head', 'documents.import'),
                ('head', 'documents.resolve'),
                ('head', 'documents.control'),
                ('head', 'documents.register'),
                ('head', 'documents.journals'),
                ('head', 'documents.casefiles'),
                ('head', 'documents.destroy'),
                ('head', 'counterparties.manage'),
                ('head', 'appeals.manage'),
                ('deputy-head', 'documents.resolve'),
                ('deputy-head', 'documents.control'),
                ('deputy-head', 'appeals.view'),
                ('head-of-unit', 'documents.resolve'),
                ('head-of-unit', 'appeals.view'),
                ('deputy-head-of-unit', 'documents.resolve'),
                ('records-clerk', 'documents.types'),
                ('records-clerk', 'documents.acquaint'),
                ('records-clerk', 'documents.import'),
                ('records-clerk', 'documents.control'),
                ('records-clerk', 'documents.register'),
                ('records-clerk', 'documents.journals'),
                ('records-clerk', 'documents.casefiles'),
                ('records-clerk', 'counterparties.manage'),
                ('records-clerk', 'appeals.manage')
            ) AS g (role, permission)
            JOIN roles AS r ON r.code = g.role
            ON CONFLICT (role_id, claim_type, claim_value) DO NOTHING;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Nothing is taken back: what this migration gave cannot be told from what an administrator gave by hand, and the
        // version before knows these permissions too.
    }
}
