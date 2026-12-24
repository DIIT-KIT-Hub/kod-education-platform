using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// Checks the challenge (in force, issued to this account for the number and the e-mail it holds now), verifies the signature of its
/// data with the machinery of the document signatures (<see cref="ISignatureVerifier"/>: one signer, a qualified signing
/// certificate of the trust list in force, carrying the account's number; the national algorithms by the IIT library)
/// as an enveloped CAdES signature holding exactly those bytes, then binds the number to the account
/// (<see cref="SignerTaxNumbers.ConfirmAsync"/>: refused when another account's owner confirmed it first), keeps the
/// signed statement as evidence, tells the other accounts holding the number and audits it. The certificate is judged
/// at the moment of receipt (review R2-W03): the challenge's ten minutes bound when the statement was signed, so the
/// signing time the browser's clock wrote neither decides nor refuses anything. A statement confirms once (its digest
/// is kept with the evidence), and only for an address its owner proved (review R2-Y01).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="challenges">Reads the challenges.</param>
/// <param name="scan">Looks for malware in the signature, which is kept as evidence.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ConfirmTaxNumberHandler(
    ICurrentUser currentUser,
    SignerTaxNumbers taxNumbers,
    TaxNumberChallenges challenges,
    UploadScan scan,
    ISignatureVerifier verifier,
    DocumentSignatureChecks checks,
    TimeProvider timeProvider) : IRequestHandler<ConfirmTaxNumberCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmTaxNumberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var challenge = challenges.Read(request.Challenge);
        if (challenge is null || challenge.UserId != me)
        {
            return TaxNumberChallenges.Invalid();
        }

        var account = await taxNumbers.ReadAsync(me, cancellationToken);
        if (!account.IsSuccess)
        {
            return account.Error;
        }

        // An administrator changed the number since the challenge was issued: it confirms nothing now. Nor does a
        // statement naming an address the account no longer has (review R2-W02: the statement names the account by it).
        var (taxNumber, confirmed, email, emailConfirmed) = account.Value;
        if (!string.Equals(taxNumber, challenge.TaxNumber, StringComparison.Ordinal) || !string.Equals(email, challenge.Email, StringComparison.OrdinalIgnoreCase))
        {
            return TaxNumberChallenges.Invalid();
        }

        if (confirmed)
        {
            return Result.Success();
        }

        // Review R2-Y01: the statement names the account by an address its owner proved (a challenge is issued only then).
        if (!emailConfirmed)
        {
            return SignerTaxNumbers.EmailUnconfirmed();
        }

        if (Decode(request.Signature) is not { } signature)
        {
            return Error.Validation(Texts.T("Не вдалося прочитати файл підпису. Підпишіть ще раз."), "signature_unreadable");
        }

        // Before the lane: a slow scanner keeps no turn of the signatures.
        var upload = new FileUpload(new MemoryStream(signature, writable: false), string.Empty, string.Empty, signature.Length);
        if (await scan.RefuseAsync(upload, "tax-number-signature", AuditTrail.Platform, cancellationToken) is { } refused)
        {
            return refused;
        }

        using var turn = await checks.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте підписати трохи пізніше."), ErrorType.Unavailable);
        }

        var now = timeProvider.GetUtcNow();
        var statement = TaxNumberChallenges.DataOf(challenge);
        var verified = await verifier.VerifyAsync(
            new SignatureEvidence(
                SignatureFormat.CAdES,
                statement,
                signature,
                null,
                challenge.IssuedAt,
                now,
                now,
                taxNumber,
                NationalSignaturePriority.High,
                Enveloped: true,
                AtReceipt: true),
            cancellationToken);
        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        // The statement and the signature are kept as the evidence of the binding (review R2-W02).
        var bound = await taxNumbers.ConfirmAsync(me, taxNumber, verified.Value.Certificate, statement, signature, cancellationToken);
        if (!bound.IsSuccess)
        {
            return bound.Error;
        }

        // Not confirmed by this call: either a parallel confirmation of the same account won (fine), or the number was
        // changed in the meantime (the challenge no longer stands).
        if (bound.Value)
        {
            return Result.Success();
        }

        var after = await taxNumbers.ReadAsync(me, cancellationToken);
        return after.IsSuccess && after.Value.Confirmed && string.Equals(after.Value.TaxNumber, taxNumber, StringComparison.Ordinal)
            ? Result.Success()
            : TaxNumberChallenges.Invalid();
    }

    /// <summary>
    /// Decodes the base64 of the signature file.
    /// </summary>
    /// <param name="base64">The base64.</param>
    /// <returns>The bytes, or <see langword="null"/> when it is no base64 or empty.</returns>
    private static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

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
