using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// <c>POST /api/v1/signing/files</c> (multipart: <c>signature</c> and the signed <c>files</c>). The largest request it takes
/// follows the settings (<see cref="SignedFilesOptions.MaxRequest"/>): Kestrel and the form reader refuse a larger one with
/// 413 before the handler runs.
/// </summary>
internal sealed class SaveSignedFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
    {
        var limit = group.ServiceProvider.GetRequiredService<IOptions<SigningOptions>>().Value.SignedFiles.MaxRequest();
        group.MapPost("files", HandleAsync)
            .RequirePermission(Permissions.Signing.Use)
            .RequireRateLimiting(SigningRateLimitPolicies.SignedFiles)
            .LimitRequestSize(limit)
            .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = limit });
    }

    /// <summary>
    /// Keeps a signature the file signing tool made in the browser with the files it signed.
    /// </summary>
    /// <param name="form">The signature parameters.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="files">The signed files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] SignedFileFormDto form,
        IFormFile signature,
        IFormFileCollection files,
        IRequestHandler<SaveSignedFileCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var streams = new List<Stream>();
        try
        {
            var uploads = new List<FileUpload>();
            foreach (var file in files.GetFiles("files"))
            {
                var content = file.OpenReadStream();
                streams.Add(content);
                uploads.Add(new FileUpload(content, file.FileName, file.ContentType, file.Length));
            }

            var signatureContent = signature.OpenReadStream();
            streams.Add(signatureContent);
            var result = await handler.HandleAsync(
                new SaveSignedFileCommand(
                    form.Format!.Value,
                    form.Packaging!.Value,
                    form.Level,
                    new FileUpload(signatureContent, signature.FileName, signature.ContentType, signature.Length),
                    uploads),
                cancellationToken);
            return result.ToCreated(id => $"{ApiRoutes.Root}/signing/files/{id}/signature");
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }
}
