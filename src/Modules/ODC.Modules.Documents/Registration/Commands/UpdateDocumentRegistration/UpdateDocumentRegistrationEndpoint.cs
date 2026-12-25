using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.UpdateDocumentRegistration;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/registration</c>.
/// </summary>
internal sealed class UpdateDocumentRegistrationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/registration", HandleAsync)
            .RequirePermission(Permissions.Documents.Register)
            .RequireRateLimiting(RegistrationRateLimitPolicies.Registrations);

    /// <summary>
    /// Corrects what the journal says of a document; its index and day stay.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">What is known of the document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        RegistrationFactsRequestDto body,
        IRequestHandler<UpdateDocumentRegistrationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateDocumentRegistrationCommand(id, body.ToFacts()), cancellationToken)).ToNoContent();
}
