using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;

/// <summary>
/// Verifies the signature of the statement by the rules of the document signatures — one signer, a qualified certificate of
/// the trust list in force at the receipt, carrying the taxpayer number this account confirmed — and records the
/// acknowledgement with its evidence. The document gets no signature: its route and its chain are not touched.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="recorder">Records acknowledgements.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="statements">Reads the statements.</param>
/// <param name="scan">Looks for malware in the signature, which is kept as evidence.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignAcquaintanceHandler(
    ICurrentUser currentUser,
    AcquaintanceRecorder recorder,
    SignerTaxNumbers taxNumbers,
    AcquaintanceStatements statements,
    UploadScan scan,
    ISignatureVerifier verifier,
    DocumentSignatureChecks checks,
    TimeProvider timeProvider) : IRequestHandler<SignAcquaintanceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SignAcquaintanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await recorder.IsAskedAsync(request.DocumentId, request.RoundId, me, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var statement = statements.Read(request.Token);
        if (statement is null || statement.UserId != me)
        {
            return AcquaintanceStatements.Invalid();
        }

        var number = await taxNumbers.RequireConfirmedAsync(me, cancellationToken);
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
        if (await scan.RefuseAsync(upload, "acquaintance-signature", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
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

        return await recorder.AcknowledgeAsync(
            request.DocumentId,
            request.RoundId,
            me,
            statement.FileSha256,
            new VerifiedStatement(statement, signature, verified.Value.Certificate),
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
}
