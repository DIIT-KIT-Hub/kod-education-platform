using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdentityProvider> builder)
    {
        builder.ToTable("identity_providers", static table => table.HasCheckConstraint("ck_identity_providers_issuer", "issuer LIKE 'https://%'"));
        builder.Property(static p => p.Name).HasMaxLength(IdentityProvider.NameMaxLength).HasColumnType("citext");
        builder.Property(static p => p.Issuer).HasMaxLength(ProviderAddress.MaxLength);
        builder.Property(static p => p.ClientIdentifier).HasMaxLength(IdentityProvider.ClientIdMaxLength);
        builder.Property(static p => p.Secret).HasMaxLength(IdentityProvider.SecretMaxLength);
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
