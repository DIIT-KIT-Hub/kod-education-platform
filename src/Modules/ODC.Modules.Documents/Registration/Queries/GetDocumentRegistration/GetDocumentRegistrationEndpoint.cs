using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;

/// <summary>
/// <c>GET /api/v1/documents/{id}/registration</c>.
/// </summary>
internal sealed class GetDocumentRegistrationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/registration", HandleAsync);

    /// <summary>
    /// Returns the registration of a document and what the user may do about it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The registration, or 404.</returns>
    private static async Task<Results<Ok<DocumentRegistrationStateDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDocumentRegistrationQuery, Result<DocumentRegistrationStateDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentRegistrationQuery(id), cancellationToken)).ToOk();
}
