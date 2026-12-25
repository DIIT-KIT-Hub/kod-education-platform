using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;

/// <summary>
/// <c>GET /api/v1/resolutions/{id}/signatures/{signatureId}</c>.
/// </summary>
internal sealed class GetResolutionSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/signatures/{signatureId:guid}", HandleAsync);

    /// <summary>
    /// Shows the statement the author signed, with the certificate it was verified with.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement.</returns>
    private static async Task<Results<Ok<ResolutionSignatureDetailsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetResolutionSignatureQuery, Result<ResolutionSignatureDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetResolutionSignatureQuery(id, signatureId), cancellationToken)).ToOk();
}
