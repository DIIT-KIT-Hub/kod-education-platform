using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.AddSignature;

/// <summary>
/// <c>POST /api/v1/documents/{id}/signatures</c>.
/// </summary>
internal sealed class AddSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/signatures", HandleAsync)
            .RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentSignatures)
            .LimitRequestSize(DocumentFileRules.MaxSignatureRequestSize);

    /// <summary>
    /// Attaches a qualified electronic signature created in the signer's browser.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="form">The signature parameters.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromForm] SignatureUploadFormDto form,
        IFormFile signature,
        IRequestHandler<AddSignatureCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = signature.OpenReadStream();
        var result = await handler.HandleAsync(
            new AddSignatureCommand(
                id,
                form.Format!.Value,
                form.Packaging!.Value,
                form.Level,
                form.KeyMedia!.Value,
                new FileUpload(content, signature.FileName, signature.ContentType, signature.Length),
                form.BaseSignatureId),
            cancellationToken);
        return result.ToCreated(signatureId => $"{ApiRoutes.Root}/documents/{id}/signatures/{signatureId}/file");
    }
}
