using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// <c>GET /api/v1/documents/{id}/verification</c>.
/// </summary>
internal sealed class GetDocumentVerificationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/verification", HandleAsync);

    /// <summary>
    /// Returns the protocol of the signatures and of the annulled ones, from what the cabinet stored: nothing is verified
    /// again.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The protocol.</returns>
    private static async Task<Results<Ok<DocumentVerificationDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentVerificationQuery(id), cancellationToken)).ToOk();
}
