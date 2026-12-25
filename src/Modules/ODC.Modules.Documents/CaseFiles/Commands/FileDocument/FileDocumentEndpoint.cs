using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.FileDocument;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/case-file</c>.
/// </summary>
internal sealed class FileDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/case-file", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DocumentFilings);

    /// <summary>
    /// Files a finished document into an open case (409 <c>document_in_package</c> for an annex, 409 <c>legal_hold</c> out of a held case).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        FileDocumentRequestDto body,
        IRequestHandler<FileDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new FileDocumentCommand(id, body.CaseFileId!.Value), cancellationToken)).ToNoContent();
}
