using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterPeople;

/// <summary>
/// Finds the people among those the user's documents name already: the filter tells nothing the register does not. A
/// document being corrected names whoever it was sent to (review R2-C02).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListRegisterPeopleHandler(OrganizationDbContext db, PositionDirectory directory, DocumentVisibility visibility)
    : IRequestHandler<ListRegisterPeopleQuery, IReadOnlyList<DocumentPersonDto>>
{
    /// <summary>
    /// How many people are offered at once.
    /// </summary>
    private const int MaxPeople = 10;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentPersonDto>> HandleAsync(ListRegisterPeopleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var words = (request.Term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (visibility.IsGuest || (request.PersonId is null && words.Sum(static w => w.Length) < 2))
        {
            return [];
        }

        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var visible = documents.Select(static d => d.Id);
        var authors = documents.Select(static d => d.AuthorId);
        var participants = db.DocumentSigners.Where(s => visible.Contains(s.DocumentId) && !withheld.Contains(s.DocumentId)).Select(static s => s.UserId);
        var addressees = db.SentVersions.Where(v => visible.Contains(v.DocumentId) && withheld.Contains(v.DocumentId)).SelectMany(static v => v.Signers).Select(static s => s.UserId);

        var people = db.Members.AsNoTracking();
        if (request.PersonId is { } person)
        {
            people = people.Where(m => m.Id == person);
        }

        foreach (var word in words.Take(4))
        {
            people = people.Where(m => m.LastName.Contains(word) || m.FirstName.Contains(word) || (m.MiddleName != null && m.MiddleName.Contains(word)));
        }

        people = people.Where(m => authors.Contains(m.Id) || participants.Contains(m.Id) || addressees.Contains(m.Id));
        var found = await directory.FindAsync(people.OrderBy(static m => m.LastName).ThenBy(static m => m.FirstName).ThenBy(static m => m.Id).Take(MaxPeople), cancellationToken);
        return [.. found.Select(static p => new DocumentPersonDto(p.Id, p.FullName, p.Position, p.PhotoId))];
    }
}
