using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.SearchAssignees;

/// <summary>
/// Finds the colleagues, the user aside. A guest finds nobody.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user, who gives nothing to themselves.</param>
/// <param name="visibility">Whether the user is a guest.</param>
internal sealed class SearchAssigneesHandler(ResolutionDesk desk, PositionDirectory directory, ICurrentUser currentUser, DocumentVisibility visibility)
    : IRequestHandler<SearchAssigneesQuery, Result<IReadOnlyList<UserLookupItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserLookupItemDto>>> HandleAsync(SearchAssigneesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return Result<IReadOnlyList<UserLookupItemDto>>.Success([]);
        }

        var me = currentUser.Id;
        var people = (await desk.GetPossiblePeopleAsync(cancellationToken)).Where(m => m.Id != me);
        return Result<IReadOnlyList<UserLookupItemDto>>.Success(await StaffSearch.FindAsync(directory, people, request.Term, cancellationToken));
    }
}
