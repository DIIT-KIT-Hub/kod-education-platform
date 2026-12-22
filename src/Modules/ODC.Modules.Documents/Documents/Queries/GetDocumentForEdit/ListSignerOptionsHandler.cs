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
/// <param name="external">Finds signers of other organizations.</param>
internal sealed class ListSignerOptionsHandler(OrganizationDbContext db, PositionDirectory directory, ICurrentUser currentUser, ExternalParticipants external) : IRequestHandler<ListSignerOptionsQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(ListSignerOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var term = request.Term;
        if (!currentUser.Has(Permissions.Documents.Create) || string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
        {
            return [];
        }

        // The people of the organization and the guests its members let in; a person who left is
        // found only as anyone of another organization is (by the whole address). A part of an address finds only the
        // people who work here: a guest's address is not shown, and letters typed one by one would spell it (audit
        // finding OBJ-06).
        var lowered = term.Trim();
        var address = EmailAddress.SearchTerm(lowered);
        var admitted = await external.GetAdmittedAsync(cancellationToken);
        var own = await directory.FindAsync(
            db.Members
                .Where(u => u.IsActive && (u.Positions.Any() || admitted.Contains(u.Id)))
                .Where(u => u.LastName.Contains(lowered) || u.FirstName.Contains(lowered) || u.Email == address || (u.Email.Contains(address) && u.Positions.Any()))
                .OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName)
                .Take(10),
            cancellationToken);
        own = await external.DescribeGuestsAsync(own, cancellationToken);

        // A person of another organization who signs documents in theirs is found by the exact e-mail.
        if (own.Count < 10)
        {
            own.AddRange((await external.SearchAsync(lowered, Permissions.Documents.Sign, currentUser.Id, cancellationToken)).Where(p => own.All(o => o.Id != p.Id)));
        }

        return own;
    }
}
