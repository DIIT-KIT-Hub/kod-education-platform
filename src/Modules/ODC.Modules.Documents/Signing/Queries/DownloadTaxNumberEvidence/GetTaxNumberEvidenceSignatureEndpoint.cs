using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;

/// <summary>
/// <c>GET /api/v1/signing/tax-number-evidence/{userId}/{id}/signature</c> (a platform administrator only).
/// </summary>
internal sealed class GetTaxNumberEvidenceSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapGet("signing/tax-number-evidence/{userId:guid}/{id:guid}/signature", HandleAsync)
            .WithTags("Signing")
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");

    /// <summary>
    /// Downloads the signature file of a confirmation.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="id">The evidence.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; 404 when the account has no such evidence.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid userId,
        Guid id,
        IRequestHandler<GetTaxNumberEvidenceSignatureQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTaxNumberEvidenceSignatureQuery(userId, id), cancellationToken)).ToFile();
}
