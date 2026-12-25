using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// <c>POST /api/v1/document-packs/{id}/installation</c>.
/// </summary>
internal sealed class InstallDocumentPackEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id}/installation", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentTypes);

    /// <summary>
    /// Creates the chosen types of a pack and its base route in one step (400 <c>document_type_limit</c>, 409
    /// <c>document_pack_changed</c>).
    /// </summary>
    /// <param name="id">The pack.</param>
    /// <param name="body">What was chosen.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was created and what was left out.</returns>
    private static async Task<Results<Ok<DocumentPackInstallationDto>, ProblemHttpResult>> HandleAsync(
        string id,
        InstallDocumentPackRequestDto body,
        IRequestHandler<InstallDocumentPackCommand, Result<DocumentPackInstallationDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new InstallDocumentPackCommand(id, body.Codes, body.IncludeRoute), cancellationToken)).ToOk();
}
