using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.CreateDocument;

/// <summary>
/// <c>POST /api/v1/documents</c>.
/// </summary>
internal sealed class CreateDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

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
        IFormFile? file,
        IRequestHandler<CreateDocumentCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var result = await handler.HandleAsync(
            new CreateDocumentCommand(
                form.Title,
                form.Description,
                form.TypeId,
                form.OrganizationUnitId,
                RouteStageInputDto.Read(form.Stages),
                new SignatureChoiceDto(form.SignatureFormat, form.SignaturePackaging, form.SignatureLevel, form.SignatureInternational),
                form.Submit,
                file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length),
                DocumentFieldInputDto.Read(form.Fields),
                form.Tags,
                form.CounterpartyIds,
                new DocumentSource(form.TemplateId, form.BodyHtml)),
            cancellationToken);
        return result.ToCreated(static id => $"{ApiRoutes.Root}/documents/{id}");
    }
}
