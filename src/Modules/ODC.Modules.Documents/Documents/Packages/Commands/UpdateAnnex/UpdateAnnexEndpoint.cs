using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/annexes/{annexId}</c>.
/// </summary>
internal sealed class UpdateAnnexEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/annexes/{annexId:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentAnnexes)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

    /// <summary>
    /// Changes the title, the description, the type, the fields or the file of an annex (author only). A new file removes
    /// the signatures of this annex. A change made from an earlier revision than the annex has is refused (409
    /// `concurrency`).
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="annexId">The annex.</param>
    /// <param name="form">The fields of the annex.</param>
    /// <param name="file">A new file (optional).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid annexId,
        [FromForm] UpdateAnnexFormDto form,
        IFormFile? file,
        IRequestHandler<UpdateAnnexCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var upload = file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length);
        return (await handler.HandleAsync(
            new UpdateAnnexCommand(id, annexId, form.Revision!.Value, form.Title, form.Description, form.TypeId, DocumentFieldInputDto.Read(form.Fields), upload),
            cancellationToken)).ToNoContent();
    }
}
