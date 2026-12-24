using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.SearchReassignmentPeople;

/// <summary>
/// Finds the people. The address of somebody who does not work here (a guest, a former member) is left out.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="routes">The routes the user may change.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class SearchReassignmentPeopleHandler(OrganizationDbContext db, ManagedRoutes routes, PositionDirectory directory)
    : IRequestHandler<SearchReassignmentPeopleQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(SearchReassignmentPeopleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Awaited)
        {
            return await StaffSearch.FindAsync(directory, routes.Staff(), request.Term, cancellationToken);
        }

        var documents = (await routes.GetDocumentsAsync(cancellationToken)).Select(static d => d.Id);
        var steps = db.DocumentSigners.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform && documents.Contains(s.DocumentId));
        var people = db.Members.AsNoTracking().Where(m => steps.Any(s => s.UserId == m.Id));
        var found = await StaffSearch.FindAsync(directory, people, request.Term, cancellationToken);
        List<UserLookupItemDto> shown = [.. found.Select(static p => p.Position is null ? p with { Email = string.Empty } : p)];
        return shown;
    }
}
