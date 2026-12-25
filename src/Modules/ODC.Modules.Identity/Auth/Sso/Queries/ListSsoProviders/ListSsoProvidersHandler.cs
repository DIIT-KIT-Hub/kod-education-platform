using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;

/// <summary>
/// Lists the enabled providers by their names, remembered for a minute. A directory is no button: its people use the usual
/// form, and whoever is not signed in is not told that one exists.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="buttons">The remembered list.</param>
internal sealed class ListSsoProvidersHandler(MasterDbContext db, SsoButtons buttons) : IRequestHandler<ListSsoProvidersQuery, IReadOnlyList<SsoProviderDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SsoProviderDto>> HandleAsync(ListSsoProvidersQuery request, CancellationToken cancellationToken)
    {
        if (buttons.Find() is { } remembered)
        {
            return remembered;
        }

        var providers = await db.IdentityProviders.AsNoTracking()
            .Where(static p => p.IsEnabled && p.Kind == IdentityProviderKind.OpenIdConnect)
            .OrderBy(static p => p.Name)
            .Select(static p => new SsoProviderDto(p.Id, p.Name))
            .ToListAsync(cancellationToken);
        buttons.Keep(providers);
        return providers;
    }
}
