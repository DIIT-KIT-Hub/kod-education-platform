using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;

/// <summary>
/// <c>PUT /api/v1/document-templates/{id}</c>.
/// </summary>
internal sealed class UpdateDocumentTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentTemplateRateLimitPolicies.DocumentTemplates)
            .LimitRequestSize(DocumentTemplateService.MaxRequestSize);

    /// <summary>
    /// Changes a template. A new file changes no document made before until its file is made anew.
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="form">The name and the state.</param>
    /// <param name="file">A new file (optional).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromForm] UpdateDocumentTemplateFormDto form,
        IFormFile? file,
        IRequestHandler<UpdateDocumentTemplateCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var upload = file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length);
        return (await handler.HandleAsync(new UpdateDocumentTemplateCommand(id, form.Name, form.IsActive!.Value, upload), cancellationToken)).ToNoContent();
    }
}
