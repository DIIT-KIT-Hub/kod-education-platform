using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Scim.Connections.Options;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.GetScimOptions;

/// <summary>
/// Offers the units the administrator manages people in and the roles that administer nobody and grant no more than the
/// administrator holds. The command checks the pair again.
/// </summary>
/// <param name="organization">The organization's database.</param>
/// <param name="catalog">The roles.</param>
/// <param name="scope">What the administrator administers.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="provisioning">What a connection may give.</param>
/// <param name="address">The address of SCIM here.</param>
/// <param name="options">The limits.</param>
internal sealed class GetScimOptionsHandler(
    OrganizationDbContext organization,
    Catalog catalog,
    IAccessScope scope,
    ICurrentUser currentUser,
    IAccountProvisioning provisioning,
    ScimAddress address,
    IOptions<ScimOptions> options) : IRequestHandler<GetScimOptionsQuery, ScimOptionsDto>
{
    /// <inheritdoc />
    public async Task<ScimOptionsDto> HandleAsync(GetScimOptionsQuery request, CancellationToken cancellationToken)
    {
        var administered = await scope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var units = await organization.OrganizationUnits.AsNoTracking()
            .OrderBy(static u => u.Name)
            .ThenBy(static u => u.Id)
            .Select(static u => new ScimChoiceDto(u.Id, u.Name))
            .ToListAsync(cancellationToken);
        units.RemoveAll(u => !administered.Contains(u.Id));
        var roles = (await catalog.GetRolesAsync(cancellationToken)).Values
            .Where(r => !r.IsAdministrator && provisioning.IsRoleAllowed(r.Permissions) && r.Permissions.All(currentUser.Has))
            .Select(static r => new ScimChoiceDto(r.Id, StoredText.Display(r.Name) ?? r.Name))
            .OrderBy(static r => r.Name, StringComparer.CurrentCulture)
            .ToList();
        var limits = options.Value;
        return new ScimOptionsDto(address.Build(), units, roles, limits.DefaultLifetimeDays, limits.LongestLifetimeDays, limits.MaxPerOrganization);
    }
}
