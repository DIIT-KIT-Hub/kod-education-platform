using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.RefuseExternalDocument;

/// <summary>
/// <c>POST /api/v1/external-signing/document/refusal</c>.
/// </summary>
internal sealed class RefuseExternalDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapPost("refusal", HandleAsync);

    /// <summary>
    /// Refuses to sign.
    /// </summary>
    /// <param name="refusal">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        RejectionRequestDto refusal,
        IRequestHandler<RefuseExternalDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RefuseExternalDocumentCommand(refusal.Reason), cancellationToken)).ToNoContent();
}
