using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUsers;

/// <summary>
/// Reads who put the seal at least once, among the uses the reader may know of.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="journal">The journal.</param>
internal sealed class ListSealUsersHandler(OrganizationDbContext db, PositionDirectory directory, SealJournal journal)
    : IRequestHandler<ListSealUsersQuery, IReadOnlyList<DocumentPersonDto>>
{
    /// <summary>
    /// How many people are offered at most.
    /// </summary>
    private const int MaxPeople = 200;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentPersonDto>> HandleAsync(ListSealUsersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uses = await journal.SelectAsync(from: null, to: null, userId: null, cancellationToken);
        var ids = await uses.Select(static u => u.UserId).Distinct().ToListAsync(cancellationToken);
        var people = db.Members.AsNoTracking().Where(m => ids.Contains(m.Id)).OrderBy(static m => m.LastName).ThenBy(static m => m.FirstName).ThenBy(static m => m.Id);
        var found = await directory.FindAsync(people.Take(MaxPeople), cancellationToken);
        return [.. found.Select(static p => new DocumentPersonDto(p.Id, p.FullName, p.Position, p.PhotoId))];
    }
}
