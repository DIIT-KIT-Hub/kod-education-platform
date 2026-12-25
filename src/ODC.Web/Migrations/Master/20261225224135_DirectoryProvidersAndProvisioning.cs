using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261225224135_DirectoryProvidersAndProvisioning : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers");

        migrationBuilder.AddColumn<string>(
            name: "base_dn",
            table: "identity_providers",
            type: "character varying(512)",
            maxLength: 512,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "identity_providers",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "OpenIdConnect");

        migrationBuilder.AddColumn<string>(
            name: "mail_attribute",
            table: "identity_providers",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "provisioned_accounts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "scim_connections.id, no foreign key: another module's table"),
                connection_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id of the organization's database, no foreign key"),
                role_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "roles.id, no foreign key: the mark outlives the role"),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provisioned_accounts", x => x.id);
                table.ForeignKey(
                    name: "fk_provisioned_accounts_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_provisioned_accounts_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "scim_connections",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id of the organization's database, no foreign key"),
                role_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "roles.id, no foreign key: a role that is gone stops the connection from creating people"),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scim_connections", x => x.id);
                table.CheckConstraint("ck_scim_connections_token_hash", "octet_length(token_hash) = 32");
                table.ForeignKey(
                    name: "fk_scim_connections_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_scim_connections_users_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers",
            sql: "(kind = 'OpenIdConnect' AND issuer LIKE 'https://%' AND base_dn IS NULL AND mail_attribute IS NULL) OR (kind = 'Directory' AND (issuer LIKE 'ldaps://%' OR issuer LIKE 'ldap://%') AND base_dn IS NOT NULL AND mail_attribute IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers",
            sql: "\"kind\" IN ('OpenIdConnect', 'Directory')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_mail_attribute",
            table: "identity_providers",
            sql: "\"mail_attribute\" IN ('Mail', 'UserPrincipalName')");

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_connection_id_external_id",
            table: "provisioned_accounts",
            columns: new[] { "connection_id", "external_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_organization_id",
            table: "provisioned_accounts",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_user_id",
            table: "provisioned_accounts",
            column: "user_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_scim_connections_created_by_id",
            table: "scim_connections",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_scim_connections_organization_id_created_at",
            table: "scim_connections",
            columns: new[] { "organization_id", "created_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "provisioned_accounts");

        migrationBuilder.DropTable(
            name: "scim_connections");

        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_mail_attribute",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "base_dn",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "mail_attribute",
            table: "identity_providers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers",
            sql: "issuer LIKE 'https://%'");
    }
}
