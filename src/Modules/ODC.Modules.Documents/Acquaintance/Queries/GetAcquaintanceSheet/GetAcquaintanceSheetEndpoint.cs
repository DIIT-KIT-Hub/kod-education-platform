using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;

/// <summary>
/// <c>GET /api/v1/documents/{id}/acquaintance/rounds/{roundId}</c>.
/// </summary>
internal sealed class GetAcquaintanceSheetEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/acquaintance/rounds/{roundId:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Reads the head of a round's sheet, for whoever keeps the rounds of the document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The head of the sheet.</returns>
    private static async Task<Results<Ok<AcquaintanceSheetDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        IRequestHandler<GetAcquaintanceSheetQuery, Result<AcquaintanceSheetDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAcquaintanceSheetQuery(id, roundId), cancellationToken)).ToOk();
}
