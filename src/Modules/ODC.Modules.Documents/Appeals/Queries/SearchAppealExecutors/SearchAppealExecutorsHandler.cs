using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppealExecutors;

/// <summary>
/// Finds the colleagues, the manager too: they may carry an appeal out themselves.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="directory">The positions of people.</param>
internal sealed class SearchAppealExecutorsHandler(AppealDesk desk, PositionDirectory directory)
    : IRequestHandler<SearchAppealExecutorsQuery, Result<IReadOnlyList<UserLookupItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserLookupItemDto>>> HandleAsync(SearchAppealExecutorsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.GetReaderAsync(cancellationToken) is not { ManagesAny: true })
        {
            return Result<IReadOnlyList<UserLookupItemDto>>.Success([]);
        }

        var people = await desk.GetPossiblePeopleAsync(cancellationToken);
        return Result<IReadOnlyList<UserLookupItemDto>>.Success(await StaffSearch.FindAsync(directory, people, request.Term, cancellationToken));
    }
}
