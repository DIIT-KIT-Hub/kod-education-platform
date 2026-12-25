using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;

/// <summary>
/// <c>POST /api/v1/case-files/roll-over</c>.
/// </summary>
internal sealed class RollOverCaseFilesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("roll-over", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Copies the nomenclature the user keeps to the next year; an index that year has already is left out.
    /// </summary>
    /// <param name="body">The year.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many cases were copied and left out.</returns>
    private static async Task<Results<Ok<RollOverResultDto>, ProblemHttpResult>> HandleAsync(
        RollOverRequestDto body,
        IRequestHandler<RollOverCaseFilesCommand, Result<RollOverResultDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RollOverCaseFilesCommand(body.FromYear), cancellationToken)).ToOk();
}
