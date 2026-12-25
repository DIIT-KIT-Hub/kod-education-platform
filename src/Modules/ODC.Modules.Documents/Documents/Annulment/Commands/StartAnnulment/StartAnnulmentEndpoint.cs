using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Annulment.Dtos;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;

/// <summary>
/// <c>POST /api/v1/documents/{id}/annulment</c>.
/// </summary>
internal sealed class StartAnnulmentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/annulment", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(AnnulmentRateLimitPolicies.DocumentAnnulments);

    /// <summary>
    /// Begins the annulment of a signed or approved document (its author or whoever manages it): makes the act and sends it to
    /// the parties. The document is annulled once the last of them signs the act. 409 <c>annulment_in_progress</c>,
    /// <c>annulment_parties_unavailable</c>, <c>annulment_limit</c>, <c>document_in_package</c>.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">Why it is annulled.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the act.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        StartAnnulmentRequestDto body,
        IRequestHandler<StartAnnulmentCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartAnnulmentCommand(id, body.Reason), cancellationToken))
            .ToCreated(static act => $"{ApiRoutes.Root}/documents/{act}");
}
