using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;

/// <summary>
/// <c>GET /api/v1/case-files/{id}/evidence</c>.
/// </summary>
internal sealed class GetCaseEvidenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/evidence", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles);

    /// <summary>
    /// Returns when the files of a case were stamped and when the evidence record is renewed.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state of the record.</returns>
    private static async Task<Results<Ok<CaseEvidenceDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetCaseEvidenceQuery, Result<CaseEvidenceDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetCaseEvidenceQuery(id), cancellationToken)).ToOk();
}
