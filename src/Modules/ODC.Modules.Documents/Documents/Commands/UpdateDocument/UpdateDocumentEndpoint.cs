using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// <c>PUT /api/v1/documents/{id}</c>.
/// </summary>
internal sealed class UpdateDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

    /// <summary>
    /// Changes a draft or rejected document (author only). Sending a new file removes every signature; removing a
    /// signer from the route removes that signer's signature. A change made from an earlier revision than the document has
    /// is refused (409 `concurrency`); one that also sends the document names the revisions of its annexes too.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="form">The document fields.</param>
    /// <param name="file">A new file (optional).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromForm] UpdateDocumentFormDto form,
        IFormFile? file,
        IRequestHandler<UpdateDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var upload = file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length);
        return (await handler.HandleAsync(
            new UpdateDocumentCommand(id, form.Revision!.Value, form.Title, form.Description, form.TypeId, form.OrganizationUnitId, RouteStageInputDto.Read(form.Stages), new SignatureChoiceDto(form.SignatureFormat, form.SignaturePackaging, form.SignatureLevel, form.SignatureInternational), form.Submit, upload, DocumentFieldInputDto.Read(form.Fields), form.Tags, form.CounterpartyIds, new DocumentSource(form.TemplateId, form.BodyHtml), AnnexRevisionInputDto.Read(form.AnnexRevisions)),
            cancellationToken)).ToNoContent();
    }
}
