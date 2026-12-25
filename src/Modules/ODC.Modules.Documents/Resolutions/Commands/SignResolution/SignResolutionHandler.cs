using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.SignResolution;

/// <summary>
/// Verifies the signature of the statement by the rules of the document signatures — one signer, a qualified certificate of
/// the trust list in force at the receipt, carrying the taxpayer number this account confirmed — and keeps it with the
/// statement. The resolution is read again after the check: one changed meanwhile was not what the author signed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="statements">Reads the statements.</param>
/// <param name="scan">Looks for malware in the signature, which is kept as evidence.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignResolutionHandler(
    OrganizationDbContext db,
    ResolutionDesk desk,
    SignerTaxNumbers taxNumbers,
    ResolutionStatements statements,
    UploadScan scan,
    ISignatureVerifier verifier,
    DocumentSignatureChecks checks,
    TimeProvider timeProvider) : IRequestHandler<SignResolutionCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SignResolutionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (var shown, var asked))
        {
            return ResolutionDesk.NotFound();
        }

        if (statements.Read(request.Token) is not { } statement || statement.UserId != shown.UserId || statement.ResolutionId != asked.Id)
        {
            return ResolutionStatements.Invalid();
        }

        if (await CheckAsync(shown, asked, statement, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var number = await taxNumbers.RequireConfirmedAsync(shown.UserId, cancellationToken);
        if (!number.IsSuccess)
        {
            return number.Error;
        }

        if (Decode(request.Signature) is not { } signature)
        {
            return Error.Validation(Texts.T("Не вдалося прочитати файл підпису. Підпишіть ще раз."), "signature_unreadable");
        }

        // Before the lane: a slow scanner keeps no turn of the signatures.
        var upload = new FileUpload(new MemoryStream(signature, writable: false), string.Empty, string.Empty, signature.Length);
        if (await scan.RefuseAsync(upload, "resolution-signature", AuditTrail.Organization, cancellationToken) is { } infected)
        {
            return infected;
        }

        using var turn = await checks.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте підписати трохи пізніше."), ErrorType.Unavailable);
        }

        var now = timeProvider.GetUtcNow();
        var verified = await verifier.VerifyAsync(
            new SignatureEvidence(
                SignatureFormat.CAdES,
                statement.Text,
                signature,
                null,
                statement.IssuedAt,
                now,
                now,
                number.Value,
                NationalSignaturePriority.High,
                Enveloped: true,
                AtReceipt: true),
            cancellationToken);
        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        var certificate = verified.Value.Certificate;
        var evidence = new SignedResolutionStatement(statement.Text, signature, certificate.IssuerName, certificate.SerialNumber);

        // What was read before the check may have changed while it ran.
        db.DiscardChanges();
        return await desk.ChangeAsync(
            request.Id,
            null,
            AuditActions.ResolutionSigned,
            async (view, resolution) =>
            {
                if (await CheckAsync(view, resolution, statement, cancellationToken) is { } changed)
                {
                    return changed;
                }

                db.ResolutionSignatures.Add(resolution.Sign(evidence, view.Moment, view.Tree.Find(resolution.ParentId)));
                return null;
            },
            cancellationToken);
    }

    /// <summary>
    /// Decodes the base64 of the signature file.
    /// </summary>
    /// <param name="base64">The base64.</param>
    /// <returns>The bytes, or <see langword="null"/> when it is no base64 or empty.</returns>
    private static byte[]? Decode(string base64)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64);
            return bytes.Length > 0 ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Refuses a statement that no longer repeats the resolution or its document.
    /// </summary>
    /// <param name="view">The resolutions of the document.</param>
    /// <param name="resolution">The resolution.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckAsync(ResolutionView view, Resolution resolution, ResolutionToSign statement, CancellationToken cancellationToken)
    {
        if (await desk.CheckSignerAsync(view, resolution, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (resolution.Wording != statement.Wording)
        {
            return Error.Concurrency();
        }

        return view.Document.IsFile(statement.FileSha256)
            ? null
            : Error.Conflict(Texts.T("Файл документа змінився, відколи Ви відкрили доручення. Підпишіть ще раз."), RouteDecisions.DocumentChangedCode);
    }
}
