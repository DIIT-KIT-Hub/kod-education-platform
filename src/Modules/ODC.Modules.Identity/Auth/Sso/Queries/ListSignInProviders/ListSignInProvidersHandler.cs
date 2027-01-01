using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

/// <summary>
/// Reads the providers with the number of the accounts linked with each.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="providers">What the slices of the providers share.</param>
/// <param name="directories">The settings of the directories.</param>
internal sealed class ListSignInProvidersHandler(MasterDbContext db, SignInProviders providers, IOptions<LdapOptions> directories) : IRequestHandler<ListSignInProvidersQuery, SignInProvidersDto>
{
    /// <inheritdoc />
    public async Task<SignInProvidersDto> HandleAsync(ListSignInProvidersQuery request, CancellationToken cancellationToken)
    {
        var rows = await db.IdentityProviders.AsNoTracking()
            .Include(static p => p.Domains)
            .OrderBy(static p => p.Name)
            .Select(static p => new { Provider = p, Version = EF.Property<uint>(p, Revisions.Version) })
            .ToListAsync(cancellationToken);
        var names = rows.ConvertAll(static row => row.Provider.LoginProvider);
        var linked = await db.UserLogins.AsNoTracking()
            .Where(l => names.Contains(l.LoginProvider))
            .GroupBy(static l => l.LoginProvider)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.Key, static g => g.Count, StringComparer.Ordinal, cancellationToken);
        var items = rows.ConvertAll(row => new SignInProviderDto(
            row.Provider.Id,
            row.Provider.Name,
            row.Provider.Issuer,
            row.Provider.ClientIdentifier,
            row.Provider.Domains.Select(static d => d.Domain).Order(StringComparer.Ordinal).ToList(),
            row.Provider.IsEnabled,
            linked.GetValueOrDefault(row.Provider.LoginProvider),
            row.Provider.CreatedAt,
            row.Provider.Kind,
            row.Provider.BaseDn,
            row.Provider.MailAttribute,
            DescribeSaml(row.Provider),
            Revisions.Of(row.Version)));
        return new SignInProvidersDto(providers.RedirectUri, IdentityProvider.MaxProviders, items, directories.Value.AllowedHosts, providers.SamlService);
    }

    /// <summary>
    /// Describes what a SAML provider has besides.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The settings, or <see langword="null"/> for a provider of another kind.</returns>
    private static SamlSettingsDto? DescribeSaml(IdentityProvider provider)
        => provider.SamlSsoUrl is { } address
            ? new SamlSettingsDto(address, SamlCertificateDto.Of(provider.ListSamlCertificates()), provider.SamlSubjectAttribute, provider.SamlEmailAttribute)
            : null;
}
