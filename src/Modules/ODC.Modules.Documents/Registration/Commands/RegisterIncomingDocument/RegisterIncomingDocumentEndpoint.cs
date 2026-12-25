using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;

/// <summary>
/// <c>POST /api/v1/incoming-documents</c>.
/// </summary>
internal sealed class RegisterIncomingDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(RegistrationRateLimitPolicies.Registrations)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

    /// <summary>
    /// Registers a received document (multipart form with its file; 409 <c>registration_duplicate</c> for one registered before).
    /// </summary>
    /// <param name="form">What the registrar writes.</param>
    /// <param name="file">The received file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the document.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] RegisterIncomingDocumentFormDto form,
        IFormFile file,
        IRequestHandler<RegisterIncomingDocumentCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(
            new RegisterIncomingDocumentCommand(
                form.Title,
                form.TypeId,
                form.OrganizationUnitId,
                form.JournalId,
                new RegistrationFacts(form.CorrespondentId, form.CorrespondentName, form.CorrespondentNumber, form.CorrespondentDate, form.Way, form.Summary, form.SheetCount, form.AnnexCount),
                DocumentFieldInputDto.Read(form.Fields),
                form.Tags,
                new FileUpload(content, file.FileName, file.ContentType, file.Length)),
            cancellationToken);
        return result.ToCreated(static id => $"{ApiRoutes.Root}/documents/{id}");
    }
}
