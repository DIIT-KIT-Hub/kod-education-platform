using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;

/// <summary>
/// <c>POST /api/v1/documents/{id}/annexes</c>.
/// </summary>
internal sealed class AddAnnexEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/annexes", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentAnnexes)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

    /// <summary>
    /// Adds an annex to a draft or a rejected document (author only; multipart form with the file). It takes the unit, the
    /// route and the signature of the main document and moves along the route with it.
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="form">The fields of the annex.</param>
    /// <param name="file">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the annex.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromForm] AddAnnexFormDto form,
        IFormFile file,
        IRequestHandler<AddAnnexCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(
            new AddAnnexCommand(
                id,
                new FileUpload(content, file.FileName, file.ContentType, file.Length),
                form.Title,
                form.Description,
                form.TypeId,
                DocumentFieldInputDto.Read(form.Fields)),
            cancellationToken);
        return result.ToCreated(static annex => $"{ApiRoutes.Root}/documents/{annex}");
    }
}
