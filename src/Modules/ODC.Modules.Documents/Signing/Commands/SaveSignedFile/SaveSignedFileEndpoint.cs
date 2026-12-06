using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// <c>POST /api/v1/signing/files</c> (multipart: <c>signature</c> and the signed <c>files</c>).
/// </summary>
internal sealed class SaveSignedFileEndpoint : IEndpoint
{
    /// <summary>
    /// The largest request: the signature, the signed files and the form (the handler checks the configured limit of
    /// the signed files).
    /// </summary>
    private const long MaxRequestSize = FileRules.MaxSignatureSize + ((SignedFilesOptions.MaxFilesLimitMegabytes + 1) * 1024L * 1024);

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapPost("signing/files", HandleAsync)
            .WithTags("Signing")
            .RequirePermission(Permissions.Signing.Use)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize), new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxRequestSize });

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
                    form.Format,
                    form.Packaging,
                    form.Level,
                    new FileUpload(signatureContent, signature.FileName, signature.ContentType, signature.Length),
                    uploads),
                cancellationToken);
            return result.ToCreated(id => $"{ApiEndpoints.Base}/signing/files/{id}/signature");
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
