using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/contract/disagreement-note</c>.
/// </summary>
internal sealed class NoteDisagreementsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/contract/disagreement-note", HandleAsync)
            .RequireRateLimiting(ContractRateLimitPolicies.ContractChanges);

    /// <summary>
    /// Changes the note on the disagreements of a contract: its responsible person, a document manager, or the author while
    /// the document is not completed.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The note.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DisagreementNoteRequestDto body,
        IRequestHandler<NoteDisagreementsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new NoteDisagreementsCommand(id, body.Note, body.ShownChangedAt!.Value), cancellationToken)).ToNoContent();
}
