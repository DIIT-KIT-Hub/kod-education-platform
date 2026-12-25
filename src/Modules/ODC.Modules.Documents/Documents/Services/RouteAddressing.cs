using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The steps of a route addressed to a position or a group (scoped): checks and names them when a route is written, and
/// finds the people behind them when the route reaches them. Only people who work in the organization are found: a guest
/// belongs to no position or group of it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
internal sealed class RouteAddressing(OrganizationDbContext db, Catalog catalog)
{
    /// <summary>
    /// How many people one step asks at once: the first of them in the order of names when a position has more holders.
    /// </summary>
    public const int MaxPeople = Document.MaxSigners;

    /// <summary>
    /// Checks the positions and the groups a route is addressed to and gives them their names.
    /// </summary>
    /// <param name="stages">The stages as the author sent them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stages with named addresses, or what is wrong with them.</returns>
    public async Task<Result<List<RouteStage>>> DescribeAsync(IReadOnlyList<RouteStage> stages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stages);
        var places = stages.SelectMany(static s => s.Participants).Where(static p => p.Address is not null).ToList();
        if (places.Count == 0)
        {
            return stages.ToList();
        }

        var names = await FindStandingAsync(places.ConvertAll(static p => p.Address!), cancellationToken);
        if (places.Exists(p => !names.ContainsKey(p.Address!)))
        {
            return Error.Validation(Texts.T("Посади або групи, якій адресовано етап, уже немає. Оберіть іншого адресата."));
        }

        return stages.Select(stage => stage with { Participants = [.. stage.Participants.Select(p => Named(p, names))] }).ToList();
    }

    /// <summary>
    /// Finds which positions (an active unit and a role) and groups still exist, and what they are called now.
    /// </summary>
    /// <param name="addresses">The addresses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names of those that exist.</returns>
    public async Task<IReadOnlyDictionary<RouteAddress, string>> FindStandingAsync(IReadOnlyCollection<RouteAddress> addresses, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var names = new Dictionary<RouteAddress, string>();
        if (addresses.Count == 0)
        {
            return names;
        }

        var sources = addresses.Select(static a => a.SourceId).Distinct().ToList();
        var units = await db.OrganizationUnits.AsNoTracking()
            .Where(u => sources.Contains(u.Id) && u.IsActive)
            .Select(static u => new { u.Id, u.Name })
            .ToDictionaryAsync(static u => u.Id, static u => u.Name, cancellationToken);
        var groups = await db.SignerGroups.AsNoTracking()
            .Where(g => sources.Contains(g.Id))
            .Select(static g => new { g.Id, g.Name })
            .ToDictionaryAsync(static g => g.Id, static g => g.Name, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        foreach (var address in addresses)
        {
            string? name = null;
            if (address.Kind == RouteSourceKind.Group)
            {
                name = groups.GetValueOrDefault(address.SourceId);
            }
            else if (address.RoleId is { } id && roles.TryGetValue(id, out var role) && units.TryGetValue(address.SourceId, out var unit))
            {
                name = $"{role.Name}, {unit}";
            }

            if (name is not null)
            {
                names[address] = name.Length > RouteAddress.NameMaxLength ? name[..RouteAddress.NameMaxLength] : name;
            }
        }

        return names;
    }

    /// <summary>
    /// Finds the people of every step the route has reached, as far as it goes; a step nobody can act on is reported once
    /// and waited for. Called after every change of a sent document, before its save. The annexes get the same people as
    /// their main document.
    /// </summary>
    /// <param name="package">The document with its annexes.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether anybody was found.</returns>
    public async Task<bool> OpenAsync(DocumentPackage package, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        var tried = new HashSet<RouteAddress>();
        var found = false;
        while (package.ReachedAddresses.FirstOrDefault(a => !tried.Contains(a.Address)) is { } address)
        {
            _ = tried.Add(address.Address);
            if (package.Resolve(address.Address, await FindPeopleAsync(address, cancellationToken), moment))
            {
                found = true;
            }
            else
            {
                package.ReportUnfilled(address.Address, moment);
            }
        }

        return found;
    }

    /// <summary>
    /// Puts the name of its address into a place of a route.
    /// </summary>
    /// <param name="participant">The place.</param>
    /// <param name="names">The names.</param>
    /// <returns>The place with its address named.</returns>
    private static RouteParticipant Named(RouteParticipant participant, IReadOnlyDictionary<RouteAddress, string> names)
        => participant.Address is { } address ? participant with { UserId = Guid.Empty, Address = address with { Name = names[address] } } : participant;

    /// <summary>
    /// Who may act on a step now: the active holders of the position, or the members of the group, with the permission its
    /// role needs.
    /// </summary>
    /// <param name="address">The step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    private async Task<List<Guid>> FindPeopleAsync(DocumentRouteAddress address, CancellationToken cancellationToken)
    {
        var holders = await db.GetMembersWithAsync(catalog, DocumentService.PermissionOf(address.Role), cancellationToken);
        var source = address.SourceId;
        var role = address.RoleId;
        var members = db.SignerGroupMembers;
        var people = address.Kind == RouteSourceKind.Group
            ? holders.Where(m => m.Positions.Any() && members.Any(g => g.GroupId == source && g.UserId == m.Id))
            : holders.Where(m => m.Positions.Any(p => p.OrganizationUnitId == source && p.RoleId == role));
        return await people.AsNoTracking()
            .OrderBy(static m => m.LastName)
            .ThenBy(static m => m.FirstName)
            .ThenBy(static m => m.Id)
            .Select(static m => m.Id)
            .Take(MaxPeople)
            .ToListAsync(cancellationToken);
    }
}
