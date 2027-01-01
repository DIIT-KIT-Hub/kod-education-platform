using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20270101234430_SamlSignInProviders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers");

        migrationBuilder.AddColumn<string>(
            name: "saml_certificates",
            table: "identity_providers",
            type: "character varying(32772)",
            maxLength: 32772,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "saml_email_attribute",
            table: "identity_providers",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "saml_sso_url",
            table: "identity_providers",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "saml_subject_attribute",
            table: "identity_providers",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers",
            sql: "(kind = 'OpenIdConnect' AND issuer LIKE 'https://%' AND base_dn IS NULL AND mail_attribute IS NULL AND saml_sso_url IS NULL AND saml_certificates IS NULL AND saml_subject_attribute IS NULL AND saml_email_attribute IS NULL) OR (kind = 'Directory' AND (issuer LIKE 'ldaps://%' OR issuer LIKE 'ldap://%') AND base_dn IS NOT NULL AND mail_attribute IS NOT NULL AND saml_sso_url IS NULL AND saml_certificates IS NULL AND saml_subject_attribute IS NULL AND saml_email_attribute IS NULL) OR (kind = 'Saml' AND base_dn IS NULL AND mail_attribute IS NULL AND saml_sso_url IS NOT NULL AND saml_sso_url LIKE 'https://%' AND saml_certificates IS NOT NULL AND saml_certificates <> '' AND (saml_subject_attribute IS NOT NULL OR saml_email_attribute IS NOT NULL))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers",
            sql: "\"kind\" IN ('OpenIdConnect', 'Directory', 'Saml')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "saml_certificates",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "saml_email_attribute",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "saml_sso_url",
            table: "identity_providers");

        migrationBuilder.DropColumn(
            name: "saml_subject_attribute",
            table: "identity_providers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_issuer",
            table: "identity_providers",
            sql: "(kind = 'OpenIdConnect' AND issuer LIKE 'https://%' AND base_dn IS NULL AND mail_attribute IS NULL) OR (kind = 'Directory' AND (issuer LIKE 'ldaps://%' OR issuer LIKE 'ldap://%') AND base_dn IS NOT NULL AND mail_attribute IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_identity_providers_kind",
            table: "identity_providers",
            sql: "\"kind\" IN ('OpenIdConnect', 'Directory')");
    }
}
