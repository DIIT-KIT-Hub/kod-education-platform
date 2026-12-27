using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;

/// <summary>
/// <c>POST /api/v1/case-files/{id}/evidence/verification</c>.
/// </summary>
internal sealed class VerifyCaseEvidenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/evidence/verification", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WithLongAnswer()
            .WorksWhileReadOnly("a check of a kept record that changes nothing but the audit trail");

    /// <summary>
    /// Reads every file of a case again and verifies its evidence record whole (409 <c>evidence_missing</c> before the first
    /// stamp). What is wrong is a part of the answer, not an error.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was found.</returns>
    private static async Task<Results<Ok<CaseEvidenceCheckDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<VerifyCaseEvidenceCommand, Result<CaseEvidenceCheckDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new VerifyCaseEvidenceCommand(id), cancellationToken)).ToOk();
}
