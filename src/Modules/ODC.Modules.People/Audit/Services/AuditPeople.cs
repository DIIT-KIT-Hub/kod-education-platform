using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Audit.Services;

/// <summary>
/// Describes the people of a page of the audit log: name, photo and where they work. A person stands with their position in
/// the organization whose trail holds the entry, else with the one of their home organization. A platform administrator
/// sees the organization too; an organization's auditor sees positions in their own organization only, and of a guest the
/// organization alone, like everywhere else (<c>ExternalParticipants.DescribeGuestsAsync</c>).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="across">Reads the positions where the people work.</param>
/// <param name="catalog">The role names of the positions.</param>
/// <param name="currentUser">The reader.</param>
/// <param name="organization">The organization of the request.</param>
internal sealed class AuditPeople(MasterDbContext db, IAcrossOrganizations across, Catalog catalog, ICurrentUser currentUser, OrganizationContext organization)
{
    /// <summary>
    /// Describes people.
    /// </summary>
    /// <param name="people">Each person with the organization whose trail names them (none: the platform's trail).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people by account and organization; an account that is gone is left out.</returns>
    public async Task<Dictionary<(Guid User, Guid? Organization), AuditPersonDto>> DescribeAsync(IReadOnlyCollection<(Guid User, Organization? Source)> people, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(people);
        var ids = people.Select(static p => p.User).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var accounts = await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(static u => new { u.Id, Name = u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty), u.PhotoId })
            .ToDictionaryAsync(static u => u.Id, cancellationToken);
        var own = currentUser.Has(Permissions.Administration.AllOrganizations) ? null : organization.Require();
        var positions = await ReadPositionsAsync(ids, own, cancellationToken);
        var homes = await across.GetHomesAsync(ids, cancellationToken);

        var described = new Dictionary<(Guid User, Guid? Organization), AuditPersonDto>();
        foreach (var (user, source) in people)
        {
            if (!accounts.TryGetValue(user, out var account))
            {
                continue;
            }

            var place = source is not null && positions.ContainsKey((source.Id, user)) ? source : homes.GetValueOrDefault(user);
            var workplace = place is null ? null : Workplace(place, positions.GetValueOrDefault((place.Id, user)), own);
            described[(user, source?.Id)] = new AuditPersonDto(user, account.Name, account.PhotoId, workplace);
        }

        return described;
    }

    /// <summary>
    /// The shown place of work: the position with its unit, then the organization. The organization is left out where the
    /// reader works in it, and where the unit of the position is the organization itself (its root).
    /// </summary>
    /// <param name="place">The organization.</param>
    /// <param name="position">The position there, as far as it is known.</param>
    /// <param name="own">The only organization the reader sees, or null for a platform administrator.</param>
    /// <returns>The text, or null.</returns>
    private static string? Workplace(Organization place, HeldPosition? position, Organization? own)
    {
        var name = place.Id == own?.Id || position?.UnitId == place.Id ? null : place.ShortName ?? place.Name;
        var parts = new[] { position?.InUnit, name }.Where(static p => !string.IsNullOrEmpty(p)).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>
    /// Reads the primary positions of the people in every organization they work in, or in the reader's own only. An
    /// organization that does not answer is left out: its people stand without a position.
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="own">The only organization the reader sees, or null for a platform administrator.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The positions by organization and person.</returns>
    private async Task<Dictionary<(Guid Organization, Guid User), HeldPosition>> ReadPositionsAsync(List<Guid> ids, Organization? own, CancellationToken cancellationToken)
    {
        // Loaded before the organizations are read side by side: the catalog has one connection to the master database.
        await catalog.GetRolesAsync(cancellationToken);
        Task<Dictionary<Guid, HeldPosition>> ReadAsync(OrganizationDbContext organizationDb, IEnumerable<Guid> people)
            => new PositionDirectory(organizationDb, catalog).GetPrimaryAsync(people, cancellationToken);

        List<Gathered<Dictionary<Guid, HeldPosition>>> read = [];
        if (own is null)
        {
            read = await across.ReadForEachAsync(ids, ReadAsync, cancellationToken);
        }
        else
        {
            await across.RunInAsync(own, async services => read.Add(new(own, await ReadAsync(services.GetRequiredService<OrganizationDbContext>(), ids))));
        }

        return read
            .SelectMany(static r => r.Value.Select(p => (r.Organization, Person: p.Key, Position: p.Value)))
            .ToDictionary(static p => (p.Organization.Id, p.Person), static p => p.Position);
    }
}
