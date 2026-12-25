using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;

/// <summary>
/// <c>POST /api/v1/documents/{id}/import/checks</c>.
/// </summary>
internal sealed class RecheckImportEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/import/checks", HandleAsync)
            .RequireRateLimiting(ImportRateLimitPolicies.DocumentImportChecks);

    /// <summary>
    /// Checks the signatures of an imported document again (its importer or whoever manages the document).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or the problem.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RecheckImportCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RecheckImportCommand(id), cancellationToken)).ToNoContent();
}
