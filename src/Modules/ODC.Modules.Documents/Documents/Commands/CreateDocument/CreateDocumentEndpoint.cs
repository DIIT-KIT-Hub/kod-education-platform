using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.CreateDocument;

/// <summary>
/// <c>POST /api/v1/documents</c> (multipart).
/// </summary>
internal sealed class CreateDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => DocumentService.MapDocuments(api)
            .MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxDocumentSize + (1024 * 1024)));

    /// <summary>
    /// Creates a document (multipart form with the file).
    /// </summary>
    /// <param name="form">The document fields.</param>
    /// <param name="file">The document file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] CreateDocumentFormDto form,
        IFormFile file,
        IRequestHandler<CreateDocumentCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(
            new CreateDocumentCommand(
                form.Title,
                form.Description,
                form.Kind!.Value,
                form.OrganizationUnitId,
                form.SigningMode!.Value,
                form.SignerIds ?? [],
                new SignatureChoiceDto(form.SignatureFormat, form.SignaturePackaging, form.SignatureLevel),
                form.Submit,
                new FileUpload(content, file.FileName, file.ContentType, file.Length)),
            cancellationToken);
        return result.ToCreated(static id => $"{ApiEndpoints.Base}/documents/{id}");
    }
}
