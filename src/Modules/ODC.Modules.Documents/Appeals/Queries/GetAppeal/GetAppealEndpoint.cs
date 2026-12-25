using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppeal;

/// <summary>
/// <c>GET /api/v1/appeals/{id}</c>.
/// </summary>
internal sealed class GetAppealEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Reads an appeal with its timeline, documents and what the user may do with it.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<AppealDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetAppealQuery, Result<AppealDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAppealQuery(id), cancellationToken)).ToOk();
}
