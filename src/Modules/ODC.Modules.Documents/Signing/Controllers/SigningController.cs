using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;
using ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;
using ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;
using ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Controllers;

/// <summary>
/// The signing tool: the files it keeps, and the proof that a taxpayer number is its signer's.
/// </summary>
[Route("api/v1/signing")]
internal sealed class SigningController : ApiControllerBase
{
    /// <summary>
    /// The rate limit of keeping a file: one person has at most <see cref="SignedFilesOptions.ConcurrentSavesPerPerson"/>
    /// saves under way.
    /// </summary>
    public const string SignedFilesPolicy = "signed-files";

    /// <summary>
    /// The rate limit of confirming a taxpayer number: one person confirms at most
    /// <see cref="RateLimitOptions.TaxNumberConfirmations"/> times an hour, since every attempt verifies a signature on the
    /// server.
    /// </summary>
    public const string TaxNumberConfirmationsPolicy = "tax-number-confirmations";

    /// <summary>
    /// Lists the current user's signed files.
    /// </summary>
    /// <param name="query">The page and the search.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page with the space used.</returns>
    [HttpGet("files")]
    [RequirePermission(Permissions.Signing.Use)]
    public async Task<Results<Ok<SignedFilesDto>, ProblemHttpResult>> ListSignedFilesAsync(
        [FromQuery] ListSignedFilesQuery query,
        IRequestHandler<ListSignedFilesQuery, Result<SignedFilesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Answers the current user's space and the limits of keeping a signed file.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The limits.</returns>
    [HttpGet("files/limits")]
    [RequirePermission(Permissions.Signing.Use)]
    public async Task<Results<Ok<SignedFileLimitsDto>, ProblemHttpResult>> GetSignedFileLimitsAsync(
        IRequestHandler<GetSignedFileLimitsQuery, Result<SignedFileLimitsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileLimitsQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Keeps a signature the file signing tool made in the browser with the files it signed.
    /// </summary>
    /// <param name="form">The signature parameters.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="files">The signed files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost("files")]
    [RequirePermission(Permissions.Signing.Use)]
    [EnableRateLimiting(SignedFilesPolicy)]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> SaveSignedFileAsync(
        [FromForm] SignedFileFormDto form,
        IFormFile signature,
        IFormFileCollection files,
        IRequestHandler<SaveSignedFileCommand, Result<Guid>> handler,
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

            var signatureContent = signature.OpenReadStream();
            streams.Add(signatureContent);
            var result = await handler.HandleAsync(
                new SaveSignedFileCommand(
                    form.Format!.Value,
                    form.Packaging!.Value,
                    form.Level,
                    new FileUpload(signatureContent, signature.FileName, signature.ContentType, signature.Length),
                    uploads),
                cancellationToken);
            return result.ToCreated(id => $"{ApiRoot}/signing/files/{id}/signature");
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Downloads the signature file.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpGet("files/{id:guid}/signature")]
    [RequirePermission(Permissions.Signing.Use)]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, "application/octet-stream")]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadSignedFileSignatureAsync(
        Guid id,
        IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileQuery(id, null), cancellationToken)).ToFile();

    /// <summary>
    /// Downloads a signed file kept beside a detached signature.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="originalId">The kept file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpGet("files/{id:guid}/originals/{originalId:guid}")]
    [RequirePermission(Permissions.Signing.Use)]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, "application/octet-stream")]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadSignedFileOriginalAsync(
        Guid id,
        Guid originalId,
        IRequestHandler<GetSignedFileQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileQuery(id, originalId), cancellationToken)).ToFile();

    /// <summary>
    /// Deletes one of the current user's signed files.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("files/{id:guid}")]
    [RequirePermission(Permissions.Signing.Use)]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteSignedFileAsync(
        Guid id,
        IRequestHandler<DeleteSignedFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteSignedFileCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Issues a challenge to bind the person's taxpayer number to their account, or tells that it is bound.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// 200 with the challenge (or <c>confirmed</c>); 403 <c>tax_number_required</c> without a number; 409
    /// <c>email_unconfirmed</c> while the owner has not proven the account's e-mail.
    /// </returns>
    [HttpPost("tax-number/challenge")]
    public async Task<Results<Ok<TaxNumberChallengeDto>, ProblemHttpResult>> IssueTaxNumberChallengeAsync(
        IRequestHandler<IssueTaxNumberChallengeCommand, Result<TaxNumberChallengeDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new IssueTaxNumberChallengeCommand(), cancellationToken)).ToOk();

    /// <summary>
    /// Binds the person's taxpayer number to their account with a signature of the challenge.
    /// </summary>
    /// <param name="body">The challenge and its signature.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// 204; 400 <c>tax_number_challenge_invalid</c> or a code of the signature check; 403 <c>tax_number_required</c>;
    /// 409 <c>tax_number_taken</c> when another account's owner confirmed the number first, <c>email_unconfirmed</c> while
    /// the owner has not proven the account's e-mail.
    /// </returns>
    [HttpPost("tax-number/confirmation")]
    [EnableRateLimiting(TaxNumberConfirmationsPolicy)]
    public async Task<Results<NoContent, ProblemHttpResult>> ConfirmTaxNumberAsync(
        ConfirmTaxNumberRequestDto body,
        IRequestHandler<ConfirmTaxNumberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmTaxNumberCommand(body.Challenge, body.Signature), cancellationToken)).ToNoContent();

    /// <summary>
    /// Lists the evidence of the account's confirmed taxpayer numbers.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The confirmations, newest first; 404 for an unknown account.</returns>
    [HttpGet("tax-number-evidence/{userId:guid}")]
    [RequirePermission(Permissions.Administration.AllOrganizations)]
    public async Task<Results<Ok<IReadOnlyList<TaxNumberEvidenceDto>>, ProblemHttpResult>> ListTaxNumberEvidenceAsync(
        Guid userId,
        IRequestHandler<ListTaxNumberEvidenceQuery, Result<IReadOnlyList<TaxNumberEvidenceDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTaxNumberEvidenceQuery(userId), cancellationToken)).ToOk();

    /// <summary>
    /// Downloads the signature file of a confirmation.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="id">The evidence.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; 404 when the account has no such evidence.</returns>
    [HttpGet("tax-number-evidence/{userId:guid}/{id:guid}/signature")]
    [RequirePermission(Permissions.Administration.AllOrganizations)]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, "application/octet-stream")]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadTaxNumberEvidenceAsync(
        Guid userId,
        Guid id,
        IRequestHandler<GetTaxNumberEvidenceSignatureQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTaxNumberEvidenceSignatureQuery(userId, id), cancellationToken)).ToFile();
}
