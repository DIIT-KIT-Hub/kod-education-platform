using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Queries.ListAbsences;

/// <summary>
/// <c>GET /api/v1/members/{memberId}/absences</c>.
/// </summary>
internal sealed class ListAbsencesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the present and planned absences of a person, and those they stand in for.
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The absences.</returns>
    private static async Task<Results<Ok<MemberAbsencesDto>, ProblemHttpResult>> HandleAsync(
        Guid memberId,
        IRequestHandler<ListAbsencesQuery, Result<MemberAbsencesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListAbsencesQuery(memberId), cancellationToken)).ToOk();
}
