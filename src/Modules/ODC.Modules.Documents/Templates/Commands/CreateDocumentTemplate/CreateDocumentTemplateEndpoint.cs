using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;

/// <summary>
/// <c>POST /api/v1/document-templates</c>.
/// </summary>
internal sealed class CreateDocumentTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentTemplateRateLimitPolicies.DocumentTemplates)
            .LimitRequestSize(DocumentTemplateService.MaxRequestSize);

    /// <summary>
    /// Adds a template (multipart form with the .docx file). One with unknown places is kept but not offered to authors.
    /// </summary>
    /// <param name="form">The name and the type.</param>
    /// <param name="file">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] CreateDocumentTemplateFormDto form,
        IFormFile file,
        IRequestHandler<CreateDocumentTemplateCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(
            new CreateDocumentTemplateCommand(form.TypeId, form.Name, new FileUpload(content, file.FileName, file.ContentType, file.Length)),
            cancellationToken);
        return result.ToCreated(static id => $"{ApiRoutes.Root}/document-templates/{id}/file");
    }
}
