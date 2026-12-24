using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;

/// <summary>
/// Finds the colleagues.
/// </summary>
/// <param name="desk">The rules of the absences.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user, who gives nobody else's tasks to themselves.</param>
internal sealed class SearchSubstitutesHandler(AbsenceDesk desk, PositionDirectory directory, ICurrentUser currentUser)
    : IRequestHandler<SearchSubstitutesQuery, Result<IReadOnlyList<UserLookupItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserLookupItemDto>>> HandleAsync(SearchSubstitutesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await desk.MayManageAsync(request.MemberId, cancellationToken))
        {
            return AbsenceDesk.NotFound();
        }

        var me = currentUser.Id;
        var people = (await desk.GetPossibleSubstitutesAsync(request.MemberId, cancellationToken)).Where(m => m.Id != me);
        return Result<IReadOnlyList<UserLookupItemDto>>.Success(await StaffSearch.FindAsync(directory, people, request.Term, cancellationToken));
    }
}
