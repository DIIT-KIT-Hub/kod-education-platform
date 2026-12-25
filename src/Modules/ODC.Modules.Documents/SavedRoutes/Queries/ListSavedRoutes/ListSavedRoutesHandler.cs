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
internal sealed class ListSavedRoutesHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    SavedRouteService routes,
    DocumentService desk,
    PositionDirectory directory,
    ExternalParticipants external) : IRequestHandler<ListSavedRoutesQuery, IReadOnlyList<SavedRouteDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SavedRouteDto>> HandleAsync(ListSavedRoutesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = currentUser.Id;
        var saved = await db.SavedRoutes.AsNoTracking()
            .Include(static r => r.Signers)
            .Where(r => r.IsShared || r.OwnerId == me)
            .ToListAsync(cancellationToken);
        if (saved.Count == 0)
        {
            return [];
        }

        var named = saved.SelectMany(static r => r.Signers).Select(static s => new RouteParticipant(s.UserId, s.Role)).ToHashSet();
        var possible = await desk.GetPossibleParticipantsAsync(named, cancellationToken);
        var people = await FindPeopleAsync([.. named.Select(static p => p.UserId).Distinct()], possible, cancellationToken);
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
                            .Select(stage => new SavedRouteStageDto([.. stage.Select(s => Describe(new RouteParticipant(s.UserId, s.Role), people, possible))], stage.First().DaysLimit)),
                    ],
                    !r.IsShared || routes.MayShare)),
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
            possible.Contains(participant));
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
