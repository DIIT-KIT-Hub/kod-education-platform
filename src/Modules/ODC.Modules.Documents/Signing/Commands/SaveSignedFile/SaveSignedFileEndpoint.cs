using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// <c>POST /api/v1/signing/files</c> (multipart: <c>signature</c> and the signed <c>files</c>). The largest request it
/// takes is <see cref="SignedFilesOptions.MaxRequest"/> of the configured settings (Kestrel and the form reader refuse a
/// larger one with 413 before the handler runs), and one person has at most
/// <see cref="SignedFilesOptions.ConcurrentSavesPerPerson"/> saves under way (rate limit <see cref="RateLimitPolicy"/>).
/// </summary>
internal sealed class SaveSignedFileEndpoint : IEndpoint
{
    /// <summary>
    /// The rate limit policy: saves under way per person.
    /// </summary>
    public const string RateLimitPolicy = "signed-files";

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        var limit = api.ServiceProvider.GetRequiredService<IOptions<SigningOptions>>().Value.SignedFiles.MaxRequest();
        api.MapPost("signing/files", HandleAsync)
            .WithTags("Signing")
            .RequirePermission(Permissions.Signing.Use)
            .RequireRateLimiting(RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(limit), new RequestFormLimitsAttribute { MultipartBodyLengthLimit = limit });
    }

    /// <summary>
    /// The partition of the rate limit <see cref="RateLimitPolicy"/> a request falls into: its person (or, signed out,
    /// its client address) with at most <paramref name="limit"/> saves under way and none waiting (429 at once).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The saves one person may have under way.</param>
    /// <returns>The partition.</returns>
    internal static RateLimitPartition<string> Partition(HttpContext context, int limit)
        => RateLimitPartition.GetConcurrencyLimiter(
            $"signed-files:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
            _ => new ConcurrencyLimiterOptions { PermitLimit = limit, QueueLimit = 0 });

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
