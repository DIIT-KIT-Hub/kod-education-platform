using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Controllers;

/// <summary>
/// Documents, their signing routes, the signing turn, the signatures and the files.
/// </summary>
[Route("api/v1/documents")]
[RequirePermission(Permissions.Documents.View)]
internal sealed class DocumentsController : ApiControllerBase
{
    /// <summary>
    /// Lists documents visible to the current user.
    /// </summary>
    /// <param name="query">The scope, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<Results<Ok<PagedResult<DocumentListItemDto>>, ProblemHttpResult>> ListDocumentsAsync(
        [FromQuery] ListDocumentsQuery query,
        IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Gets a document with its signing route and signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document or the problem.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<DocumentDetailsDto>, ProblemHttpResult>> GetDocumentAsync(
        Guid id,
        IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the signatures of a document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures.</returns>
    [HttpGet("{id:guid}/signatures")]
    public async Task<Results<Ok<IReadOnlyList<DocumentSignatureItemDto>>, ProblemHttpResult>> ListDocumentSignaturesAsync(
        Guid id,
        IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> handler,
        CancellationToken cancellationToken)
    {
        var document = await handler.HandleAsync(new GetDocumentQuery(id), cancellationToken);
        return document.IsSuccess ? TypedResults.Ok(document.Value.Signatures) : document.Error.ToProblem();
    }

    /// <summary>
    /// Gets a document as the editor shows it: details, route and the signers whose signatures are on the current file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The editor's data.</returns>
    [HttpGet("{id:guid}/edit")]
    [RequirePermission(Permissions.Documents.Create)]
    public async Task<Results<Ok<DocumentEditModelDto>, ProblemHttpResult>> GetDocumentForEditAsync(
        Guid id,
        IRequestHandler<GetDocumentForEditQuery, Result<DocumentEditModelDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentForEditQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Gets the units the user may register documents in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    [HttpGet("author-units")]
    [RequirePermission(Permissions.Documents.Create)]
    public async Task<Ok<IReadOnlyList<UnitOptionDto>>> ListAuthorUnitsAsync(
        IRequestHandler<ListAuthorUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListAuthorUnitsQuery(), cancellationToken));

    /// <summary>
    /// Finds active users to add to a signing route.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    [HttpGet("signers")]
    [RequirePermission(Permissions.Documents.Create)]
    [EnableRateLimiting(RateLimitPolicies.PeopleSearch)]
    public async Task<Ok<IReadOnlyList<UserLookupItemDto>>> ListSignersAsync(
        IRequestHandler<ListSignerOptionsQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListSignerOptionsQuery(term ?? string.Empty), cancellationToken));

    /// <summary>
    /// Creates a document (multipart form with the file).
    /// </summary>
    /// <param name="form">The document fields.</param>
    /// <param name="file">The document file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    [RequirePermission(Permissions.Documents.Create)]
    [RequestSizeLimit(UploadRequestLimits.Document)]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CreateDocumentAsync(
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
        return result.ToCreated(static id => $"{ApiRoutes.Root}/documents/{id}");
    }

    /// <summary>
    /// Changes a draft or rejected document (author only). Sending a new file removes every signature; removing a
    /// signer from the route removes that signer's signature.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="form">The document fields.</param>
    /// <param name="file">A new file (optional).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Documents.Create)]
    [RequestSizeLimit(UploadRequestLimits.Document)]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateDocumentAsync(
        Guid id,
        [FromForm] UpdateDocumentFormDto form,
        IFormFile? file,
        IRequestHandler<UpdateDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var upload = file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length);
        return (await handler.HandleAsync(
            new UpdateDocumentCommand(id, form.Title, form.Description, form.Kind!.Value, form.OrganizationUnitId, form.SigningMode!.Value, form.SignerIds ?? [], new SignatureChoiceDto(form.SignatureFormat, form.SignaturePackaging, form.SignatureLevel), form.Submit, upload),
            cancellationToken)).ToNoContent();
    }

    /// <summary>
    /// Changes the life-cycle state: submit for signing, withdraw to drafts or archive.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The target state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/status")]
    [RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> ChangeDocumentStatusAsync(
        Guid id,
        DocumentStatusRequestDto status,
        IRequestHandler<ChangeDocumentStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeDocumentStatusCommand(id, status.Status!.Value), cancellationToken)).ToNoContent();

    /// <summary>
    /// Takes a document back from the archive into the state it was archived in.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/restore")]
    [RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> RestoreDocumentAsync(
        Guid id,
        IRequestHandler<RestoreDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RestoreDocumentCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a document without signatures.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteDocumentAsync(
        Guid id,
        IRequestHandler<DeleteDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteDocumentCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Takes the turn to sign the document and returns the version to add the signature to (409 while another signer
    /// holds the turn).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signing session.</returns>
    [HttpPost("{id:guid}/signing-session")]
    [RequirePermission(Permissions.Documents.Sign)]
    public async Task<Results<Ok<SigningSessionDto>, ProblemHttpResult>> BeginSigningTurnAsync(
        Guid id,
        IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new BeginSigningTurnCommand(id), cancellationToken)).ToOk();

    /// <summary>
    /// Gives up the turn to sign the document (the signing window was closed).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    [HttpDelete("{id:guid}/signing-session")]
    [RequirePermission(Permissions.Documents.Sign)]
    public async Task<Results<NoContent, ProblemHttpResult>> EndSigningTurnAsync(
        Guid id,
        IRequestHandler<EndSigningTurnCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndSigningTurnCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Attaches a qualified electronic signature created in the signer's browser.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="form">The signature parameters.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost("{id:guid}/signatures")]
    [RequirePermission(Permissions.Documents.Sign)]
    [EnableRateLimiting(RateLimitPolicies.DocumentSignatures)]
    [RequestSizeLimit(UploadRequestLimits.Signature)]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> AddSignatureAsync(
        Guid id,
        [FromForm] SignatureUploadFormDto form,
        IFormFile signature,
        IRequestHandler<AddSignatureCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = signature.OpenReadStream();
        var result = await handler.HandleAsync(
            new AddSignatureCommand(
                id,
                form.Format!.Value,
                form.Packaging!.Value,
                form.Level,
                form.KeyMedia!.Value,
                new FileUpload(content, signature.FileName, signature.ContentType, signature.Length),
                form.BaseSignatureId),
            cancellationToken);
        return result.ToCreated(signatureId => $"{ApiRoutes.Root}/documents/{id}/signatures/{signatureId}/file");
    }

    /// <summary>
    /// Declines to sign the document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="rejection">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 on success.</returns>
    [HttpPost("{id:guid}/rejections")]
    [RequirePermission(Permissions.Documents.Sign)]
    public async Task<Results<Created, ProblemHttpResult>> RejectDocumentAsync(
        Guid id,
        RejectionRequestDto rejection,
        IRequestHandler<RejectDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RejectDocumentCommand(id, rejection.Reason), cancellationToken);
        return result.IsSuccess ? TypedResults.Created($"{ApiRoutes.Root}/documents/{id}") : result.Error.ToProblem();
    }

    /// <summary>
    /// Downloads the file of an annulled signature.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The annulled signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature file.</returns>
    [HttpGet("{id:guid}/annulled-signatures/{signatureId:guid}/file")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAnnulledSignatureAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAnnulledSignatureFileQuery(id, signatureId, SignedVersion: false), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads the version of the document an annulled signature was made on.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The annulled signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document version.</returns>
    [HttpGet("{id:guid}/annulled-signatures/{signatureId:guid}/document")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAnnulledVersionAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetAnnulledSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAnnulledSignatureFileQuery(id, signatureId, SignedVersion: true), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads the document file (the browser signs exactly these bytes).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpGet("{id:guid}/file")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadDocumentFileAsync(
        Guid id,
        IRequestHandler<GetDocumentFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentFileQuery(id), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads a signature file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature file.</returns>
    [HttpGet("{id:guid}/signatures/{signatureId:guid}/file")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadDocumentSignatureAsync(
        Guid id,
        Guid signatureId,
        IRequestHandler<GetSignatureFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignatureFileQuery(id, signatureId), cancellationToken)).ToFile();
}
