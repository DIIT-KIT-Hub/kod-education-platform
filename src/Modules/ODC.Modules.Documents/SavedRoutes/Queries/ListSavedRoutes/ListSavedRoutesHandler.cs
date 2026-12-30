using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// Reads the routes, then the people of all of them at once.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="desk">The shared document rules (who may take part).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="external">Describes people of other organizations.</param>
/// <param name="addressing">The positions and groups a route is addressed to.</param>
internal sealed class ListSavedRoutesHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    SavedRouteService routes,
    DocumentService desk,
    PositionDirectory directory,
    ExternalParticipants external,
    RouteAddressing addressing) : IRequestHandler<ListSavedRoutesQuery, IReadOnlyList<SavedRouteDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SavedRouteDto>> HandleAsync(ListSavedRoutesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = currentUser.Id;
        var rows = await db.SavedRoutes.AsNoTracking()
            .Include(static r => r.Signers)
            .Where(r => r.IsShared || r.OwnerId == me)
            .Select(static r => new { Route = r, Version = EF.Property<uint>(r, Revisions.Version) })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var saved = rows.ConvertAll(static row => row.Route);
        var versions = rows.ToDictionary(static row => row.Route.Id, static row => row.Version);
        var named = saved.SelectMany(static r => r.Signers).Where(static s => s.SourceKind == RouteSourceKind.Person).Select(static s => s.Place).ToHashSet();
        var possible = await desk.GetPossibleParticipantsAsync(named, unitId: null, cancellationToken);
        var people = await FindPeopleAsync([.. named.Select(static p => p.UserId).Distinct()], possible, cancellationToken);
        var addresses = await addressing.FindStandingAsync([.. saved.SelectMany(static r => r.Signers).Select(static s => s.Address).OfType<RouteAddress>()], cancellationToken);
        return
        [
            .. saved
                .OrderByDescending(static r => r.IsShared)
                .ThenBy(static r => r.Name, StringComparer.CurrentCulture)
                .ThenBy(static r => r.Id)
                .Select(r => new SavedRouteDto(
                    r.Id,
                    r.Name,
                    r.IsShared,
                    SignatureOf(r),
                    [
                        .. r.Signers
                            .OrderBy(static s => s.Order)
                            .GroupBy(static s => s.Stage)
                            .Select(stage => new SavedRouteStageDto([.. stage.Select(s => s.Address is null ? Describe(s.Place, people, possible) : Describe(s, addresses))], stage.First().DaysLimit, StageConditionDto.Of(r.ConditionalStages.FirstOrDefault(c => c.Stage == stage.Key)?.Conditions))),
                    ],
                    !r.IsShared || routes.MayShare,
                    r.ForTypeId,
                    Revisions.Of(versions[r.Id]))),
        ];
    }

    /// <summary>
    /// The signature a route sets, if it does.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns>The signature, or <see langword="null"/>.</returns>
    private static SignatureProfileDto? SignatureOf(SavedRoute route)
        => route is { SignatureFormat: { } format, SignaturePackaging: { } packaging, SignatureLevel: { } level }
            ? new SignatureProfileDto(format, packaging, level, route.SignatureInternational)
            : null;

    /// <summary>
    /// Describes a person of a route.
    /// </summary>
    /// <param name="participant">The person and their role.</param>
    /// <param name="people">The people found.</param>
    /// <param name="possible">Who may take part in which role.</param>
    /// <returns>What the route shows of them.</returns>
    private static SavedRouteParticipantDto Describe(RouteParticipant participant, Dictionary<Guid, UserLookupItemDto> people, IReadOnlySet<RouteParticipant> possible)
    {
        var person = people.GetValueOrDefault(participant.UserId);
        return new SavedRouteParticipantDto(
            participant.UserId,
            person?.FullName,
            string.IsNullOrEmpty(person?.Email) ? null : person.Email,
            string.IsNullOrEmpty(person?.Position) ? null : person.Position,
            person?.PhotoId,
            participant.Role,
            possible.Contains(participant),
            RouteSourceKind.Person,
            RoleId: null);
    }

    /// <summary>
    /// Describes a place addressed to a position or a group.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="names">The positions and groups that still exist, as they are called now.</param>
    /// <returns>What the route shows of it.</returns>
    private static SavedRouteParticipantDto Describe(SavedRouteSigner place, IReadOnlyDictionary<RouteAddress, string> names)
    {
        var name = names.GetValueOrDefault(place.Address!);
        return new SavedRouteParticipantDto(place.SourceId!.Value, name ?? place.SourceName, null, null, null, place.Role, name is not null, place.SourceKind, place.RoleId);
    }

    /// <summary>
    /// Finds the people: those the organization knows, then the participants of other organizations it has no copy of.
    /// Whoever has no position here is described without the e-mail, like the search of people does.
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="possible">Who of them may take part in which role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people found.</returns>
    private async Task<Dictionary<Guid, UserLookupItemDto>> FindPeopleAsync(List<Guid> ids, IReadOnlySet<RouteParticipant> possible, CancellationToken cancellationToken)
    {
        var known = await directory.FindAsync(db.Members.Where(m => ids.Contains(m.Id)), cancellationToken);
        var people = (await external.DescribeGuestsAsync(known, cancellationToken)).ToDictionary(static p => p.Id);
        var unknown = possible.Where(p => !people.ContainsKey(p.UserId)).GroupBy(static p => DocumentService.PermissionOf(p.Role), static p => p.UserId).ToList();
        foreach (var group in unknown)
        {
            foreach (var person in await external.DescribeEligibleAsync([.. group], group.Key, cancellationToken))
            {
                people[person.Id] = person;
            }
        }

        return people;
    }
}
