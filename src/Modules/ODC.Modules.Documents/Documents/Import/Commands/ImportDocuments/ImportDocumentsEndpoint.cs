using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;

/// <summary>
/// <c>POST /api/v1/document-imports</c> (multipart: the fields and <c>files</c>). The largest request follows the settings
/// (<see cref="ImportOptions.MaxRequestMegabytes"/>).
/// </summary>
internal sealed class ImportDocumentsEndpoint : IEndpoint
{
    /// <summary>
    /// The most values of a form. The largest one the contract allows (every document with all its fields, tags and
    /// counterparties) holds more than the framework's 1024.
    /// </summary>
    private const int MaxFormValues = 4096;

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
    {
        var limit = group.ServiceProvider.GetRequiredService<IOptions<ImportOptions>>().Value.MaxRequestMegabytes * 1024L * 1024;
        group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(ImportRateLimitPolicies.DocumentImports)
            .LimitRequestSize(limit)
            .WithFormOptions(valueCountLimit: MaxFormValues, multipartBodyLengthLimit: limit);
    }

    /// <summary>
    /// Checks files signed outside the cabinet and, with <c>commit</c>, makes documents of them. Every file is accepted or
    /// refused by itself.
    /// </summary>
    /// <param name="form">What the documents are registered with.</param>
    /// <param name="files">The signed files and the originals of separate signatures.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The report, a line for every signed file.</returns>
    private static async Task<Results<Ok<ImportReportDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] ImportDocumentsFormDto form,
        IFormFileCollection files,
        IRequestHandler<ImportDocumentsCommand, Result<ImportReportDto>> handler,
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

            var result = await handler.HandleAsync(new ImportDocumentsCommand(form.Commit, form.OrganizationUnitId, form.TypeId, form.Items, uploads), cancellationToken);
            return result.ToOk();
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
