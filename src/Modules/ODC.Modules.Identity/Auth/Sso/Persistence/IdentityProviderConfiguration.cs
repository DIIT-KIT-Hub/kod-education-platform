using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Sso.Persistence;

/// <summary>
/// Maps the sign-in providers and their e-mail domains.
/// </summary>
internal sealed class IdentityProviderConfiguration : IEntityTypeConfiguration<IdentityProvider>, IEntityTypeConfiguration<IdentityProviderDomain>
{
    /// <summary>
    /// The unique index of the names.
    /// </summary>
    public const string NameIndex = "ix_identity_providers_name";

    /// <summary>
    /// The unique index that gives a domain to one provider.
    /// </summary>
    public const string DomainIndex = "ix_identity_provider_domains_domain";

    /// <summary>
    /// The address and the settings each kind has: a directory is never asked without TLS (<c>ldap://</c> turns it on first),
    /// and a SAML provider never stands without a certificate.
    /// </summary>
    private const string AddressCheck = "(kind = 'OpenIdConnect' AND issuer LIKE 'https://%' AND base_dn IS NULL AND mail_attribute IS NULL AND " + NoSaml + ") "
        + "OR (kind = 'Directory' AND (issuer LIKE 'ldaps://%' OR issuer LIKE 'ldap://%') AND base_dn IS NOT NULL AND mail_attribute IS NOT NULL AND " + NoSaml + ") "
        + "OR (kind = 'Saml' AND base_dn IS NULL AND mail_attribute IS NULL AND saml_sso_url IS NOT NULL AND saml_sso_url LIKE 'https://%' "
        + "AND saml_certificates IS NOT NULL AND saml_certificates <> '' AND (saml_subject_attribute IS NOT NULL OR saml_email_attribute IS NOT NULL))";

    /// <summary>
    /// No setting of a SAML provider.
    /// </summary>
    private const string NoSaml = "saml_sso_url IS NULL AND saml_certificates IS NULL AND saml_subject_attribute IS NULL AND saml_email_attribute IS NULL";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdentityProvider> builder)
    {
        builder.ToTable("identity_providers", static table => table.HasCheckConstraint("ck_identity_providers_issuer", AddressCheck));
        builder.Property(static p => p.Kind).HasDefaultValue(IdentityProviderKind.OpenIdConnect);
        builder.Property(static p => p.BaseDn).HasMaxLength(DirectorySettings.BaseDnMaxLength);
        builder.Property(static p => p.Name).HasMaxLength(IdentityProvider.NameMaxLength).HasColumnType("citext");
        builder.Property(static p => p.Issuer).HasMaxLength(ProviderAddress.MaxLength);
        builder.Property(static p => p.ClientIdentifier).HasMaxLength(IdentityProvider.ClientIdMaxLength);
        builder.Property(static p => p.Secret).HasMaxLength(IdentityProvider.SecretMaxLength);
        builder.Property(static p => p.SamlSsoUrl).HasMaxLength(ProviderAddress.MaxLength);
        builder.Property(static p => p.SamlCertificates).HasMaxLength(SamlSettings.CertificatesMaxLength);
        builder.Property(static p => p.SamlSubjectAttribute).HasMaxLength(SamlSettings.AttributeMaxLength);
        builder.Property(static p => p.SamlEmailAttribute).HasMaxLength(SamlSettings.AttributeMaxLength);
        builder.Ignore(static p => p.LoginProvider);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static p => p.Name).IsUnique().HasDatabaseName(NameIndex);
        builder.HasMany(static p => p.Domains)
            .WithOne()
            .HasForeignKey(static d => d.ProviderId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdentityProviderDomain> builder)
    {
        builder.ToTable("identity_provider_domains", static table => table.HasCheckConstraint("ck_identity_provider_domains_domain", "domain = lower(domain) AND domain LIKE '%_._%'"));
        builder.Property(static d => d.Domain).HasMaxLength(IdentityProviderDomain.MaxLength);
        builder.HasIndex(static d => d.Domain).IsUnique().HasDatabaseName(DomainIndex);
        builder.HasIndex(static d => d.ProviderId);
    }
}
