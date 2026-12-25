using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;

/// <summary>
/// <c>POST /api/v1/external-signing/document/signatures</c>: the form of a member's signature.
/// </summary>
internal sealed class AddExternalSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("signatures", HandleAsync)
            .RequireRateLimiting(DocumentRateLimitPolicies.DocumentSignatures)
            .LimitRequestSize(DocumentFileRules.MaxSignatureRequestSize);

    /// <summary>
    /// Attaches a signature.
    /// </summary>
    /// <param name="form">What the browser says of it.</param>
    /// <param name="signature">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier of the signature.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] SignatureUploadFormDto form,
        IFormFile signature,
        IRequestHandler<AddExternalSignatureCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = signature.OpenReadStream();
        var result = await handler.HandleAsync(
            new AddExternalSignatureCommand(
                form.Format!.Value,
                form.Packaging!.Value,
                form.Level,
                form.KeyMedia!.Value,
                new FileUpload(content, signature.FileName, signature.ContentType, signature.Length),
                form.BaseSignatureId),
            cancellationToken);
        return result.ToCreated(static _ => $"{ApiRoutes.Root}/external-signing/document/signed-file");
    }
}
