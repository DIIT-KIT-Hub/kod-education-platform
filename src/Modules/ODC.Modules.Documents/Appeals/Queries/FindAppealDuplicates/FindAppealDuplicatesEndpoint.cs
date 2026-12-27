using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;

/// <summary>
/// <c>POST /api/v1/appeals/duplicate-searches</c>.
/// </summary>
internal sealed class FindAppealDuplicatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("duplicate-searches", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Searches)
            .WorksWhileReadOnly("a read: a search whose names travel in the body");

    /// <summary>
    /// Finds earlier appeals of the same applicant about the same. It only suggests: nothing is refused by it.
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<IReadOnlyList<AppealDuplicateDto>>, ProblemHttpResult>> HandleAsync(
        AppealDuplicateRequestDto body,
        IRequestHandler<FindAppealDuplicatesQuery, Result<IReadOnlyList<AppealDuplicateDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new FindAppealDuplicatesQuery(body.ApplicantName, body.Subject), cancellationToken)).ToOk();
}
