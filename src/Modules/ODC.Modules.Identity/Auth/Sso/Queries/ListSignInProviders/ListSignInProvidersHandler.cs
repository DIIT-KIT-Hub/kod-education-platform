using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Options;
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
        var rows = await db.IdentityProviders.AsNoTracking().Include(static p => p.Domains).OrderBy(static p => p.Name).ToListAsync(cancellationToken);
        var names = rows.ConvertAll(static p => p.LoginProvider);
        var linked = await db.UserLogins.AsNoTracking()
            .Where(l => names.Contains(l.LoginProvider))
            .GroupBy(static l => l.LoginProvider)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.Key, static g => g.Count, StringComparer.Ordinal, cancellationToken);
        var items = rows.ConvertAll(p => new SignInProviderDto(
            p.Id,
            p.Name,
            p.Issuer,
            p.ClientIdentifier,
            p.Domains.Select(static d => d.Domain).Order(StringComparer.Ordinal).ToList(),
            p.IsEnabled,
            linked.GetValueOrDefault(p.LoginProvider),
            p.CreatedAt,
            p.Kind,
            p.BaseDn,
            p.MailAttribute));
        return new SignInProvidersDto(providers.RedirectUri, IdentityProvider.MaxProviders, items, directories.Value.AllowedHosts);
    }
}
