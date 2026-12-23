using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;

/// <summary>
/// <c>GET /api/v1/signing/tax-number-evidence/{userId}/{id}/signature</c>.
/// </summary>
internal sealed class DownloadTaxNumberEvidenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("tax-number-evidence/{userId:guid}/{id:guid}/signature", HandleAsync)
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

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
