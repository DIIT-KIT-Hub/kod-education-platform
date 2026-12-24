using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;

/// <summary>
/// <c>GET /api/v1/documents/{id}/verification-code</c>.
/// </summary>
internal sealed class GetVerificationCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/verification-code", HandleAsync);

    /// <summary>
    /// Returns the code, if the document has one, and what the person may do with it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The code.</returns>
    private static async Task<Results<Ok<DocumentVerificationCodeDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetVerificationCodeQuery, Result<DocumentVerificationCodeDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetVerificationCodeQuery(id), cancellationToken)).ToOk();
}
