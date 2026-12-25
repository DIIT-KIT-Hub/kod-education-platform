using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;

/// <summary>
/// <c>GET /api/v1/appeals/deadline</c>.
/// </summary>
internal sealed class GetAppealDeadlineEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("deadline", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage);

    /// <summary>
    /// Previews the deadline of an appeal registered today.
    /// </summary>
    /// <param name="kind">What it is.</param>
    /// <param name="receivedOn">The Kyiv day it was received.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="receivedTime">The Kyiv time an urgent request was received.</param>
    /// <param name="isSimple">Whether an appeal needs no additional study.</param>
    /// <param name="isUrgent">Whether a request for information is urgent.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<AppealDeadlineDto>, ProblemHttpResult>> HandleAsync(
        AppealKind kind,
        DateOnly receivedOn,
        IRequestHandler<GetAppealDeadlineQuery, Result<AppealDeadlineDto>> handler,
        CancellationToken cancellationToken,
        TimeOnly? receivedTime = null,
        bool isSimple = false,
        bool isUrgent = false)
        => (await handler.HandleAsync(new GetAppealDeadlineQuery(kind, receivedOn, receivedTime, isSimple, isUrgent), cancellationToken)).ToOk();
}
