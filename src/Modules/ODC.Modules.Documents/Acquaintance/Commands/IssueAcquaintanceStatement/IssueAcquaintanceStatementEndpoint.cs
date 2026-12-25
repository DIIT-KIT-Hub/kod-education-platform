using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.IssueAcquaintanceStatement;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/statement</c>.
/// </summary>
internal sealed class IssueAcquaintanceStatementEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/statement", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentDecisions);

    /// <summary>
    /// Writes the statement the person signs in the browser to acknowledge the document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The round and the file that was shown.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement; 403 <c>tax_number_required</c>; 409 <c>tax_number_unconfirmed</c>, <c>document_changed</c>.</returns>
    private static async Task<Results<Ok<AcquaintanceStatementDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ConfirmAcquaintanceRequestDto body,
        IRequestHandler<IssueAcquaintanceStatementCommand, Result<AcquaintanceStatementDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new IssueAcquaintanceStatementCommand(id, body.RoundId!.Value, body.FileSha256), cancellationToken)).ToOk();
}
