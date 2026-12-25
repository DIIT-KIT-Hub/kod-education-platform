using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.RegisterDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/registration</c>.
/// </summary>
internal sealed class RegisterDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/registration", HandleAsync)
            .RequirePermission(Permissions.Documents.Register)
            .RequireRateLimiting(RegistrationRateLimitPolicies.Registrations);

    /// <summary>
    /// Registers a document in a journal: its number becomes the next index (409 <c>registration_duplicate</c> for a document of a correspondent registered before).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The journal and what is known of the document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        RegisterDocumentRequestDto body,
        IRequestHandler<RegisterDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var facts = body.Facts?.ToFacts() ?? new RegistrationFacts();
        return (await handler.HandleAsync(new RegisterDocumentCommand(id, body.JournalId!.Value, facts, body.AnswersDocumentId), cancellationToken)).ToNoContent();
    }
}
