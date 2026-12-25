using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Finds the people.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="external">Finds participants of other organizations.</param>
/// <param name="seals">Who may be asked for the seal of the organization.</param>
internal sealed class ListSignerOptionsHandler(OrganizationDbContext db, PositionDirectory directory, ICurrentUser currentUser, ExternalParticipants external, SealKeepers seals) : IRequestHandler<ListSignerOptionsQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(ListSignerOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var words = (request.Term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var term = string.Join(' ', words);
        if (!currentUser.Has(Permissions.Documents.Create) || term.Length < 2)
        {
            return [];
        }

        // The people of the organization and the guests its members let in; a person who left is
        // found only as anyone of another organization is (by the whole address). A part of an address finds only the
        // people who work here: a guest's address is not shown, and letters typed one by one would spell it (audit
        // finding OBJ-06).
        var admitted = await external.GetAdmittedAsync(cancellationToken);

        // The seal is put only by its keepers, who work here: nobody of another organization, a guest included, is offered.
        var isSeal = request.Role == ParticipantRole.Seal;
        var people = isSeal
            ? await seals.GetHoldersAsync(cancellationToken)
            : db.Members.Where(u => u.IsActive && (u.Positions.Any() || admitted.Contains(u.Id)));

        // Every word must match a part of the name or the e-mail, like in the picker of the chats ("Іван Петренко" finds
        // "Петренко Іван").
        foreach (var word in words.Take(4))
        {
            var address = EmailAddress.SearchTerm(word);
            people = people.Where(u => u.LastName.Contains(word) || u.FirstName.Contains(word) || (u.MiddleName != null && u.MiddleName.Contains(word)) || u.Email == address || (u.Email.Contains(address) && u.Positions.Any()));
        }

        var own = await directory.FindAsync(people.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).Take(10), cancellationToken);
        own = await external.DescribeGuestsAsync(own, cancellationToken);

        // A person of another organization who may do in theirs what the route would ask of them is found by the exact e-mail.
        if (!isSeal && own.Count < 10)
        {
            own.AddRange((await external.SearchAsync(term, DocumentService.PermissionOf(request.Role), currentUser.Id, cancellationToken)).Where(p => own.All(o => o.Id != p.Id)));
        }

        return own;
    }
}
