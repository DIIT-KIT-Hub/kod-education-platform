using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// <c>POST /api/v1/document-reassignments</c>.
/// </summary>
internal sealed class ReassignDocumentsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Manage)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.DocumentReassignments);

    /// <summary>
    /// Replaces a person on every route that still waits for them, at most 500 documents at once (403
    /// <c>step_up_required</c> without a fresh confirmation).
    /// </summary>
    /// <param name="body">The two people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    private static async Task<Results<Ok<ReassignmentResultDto>, ProblemHttpResult>> HandleAsync(
        ReassignDocumentsRequestDto body,
        IRequestHandler<ReassignDocumentsCommand, Result<ReassignmentResultDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReassignDocumentsCommand(body.FromId!.Value, body.ToId!.Value), cancellationToken)).ToOk();
}
