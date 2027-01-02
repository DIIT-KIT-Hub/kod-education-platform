using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;

/// <summary>
/// Handles <see cref="IdentifyExternalSignerCommand"/>: the signature is verified like that of a document, and its certificate
/// must carry every number the author named. An attempt is reserved before anything is verified, so parallel ones never pass
/// the limit together; only a key of somebody else keeps it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="accessor">The request.</param>
/// <param name="desk">Checks the invitation.</param>
/// <param name="challenges">Reads the statement.</param>
/// <param name="guards">Counts the keys of other people.</param>
/// <param name="scan">Scans the signature.</param>
/// <param name="checks">The server's lane of the signatures.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="europeanVerifier">Verifies one made with a certificate issued in the EU.</param>
/// <param name="invitations">Writes the audit entries.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class IdentifyExternalSignerHandler(
    OrganizationDbContext db,
    IHttpContextAccessor accessor,
    ExternalDesk desk,
    ExternalChallenges challenges,
    SignInGuardStore guards,
    UploadScan scan,
    DocumentSignatureChecks checks,
    ISignatureVerifier verifier,
    IEuropeanSignatureVerifier europeanVerifier,
    ExternalInvitations invitations,
    IAuditLogger audit,
    TimeProvider time) : IRequestHandler<IdentifyExternalSignerCommand, Result<ExternalSession>>
{
    /// <summary>
    /// The code of the refusal of a key of somebody else.
    /// </summary>
    internal const string OtherKeyCode = "external_key_mismatch";

    /// <summary>
    /// The code of the refusal after several of them.
    /// </summary>
    internal const string LockedCode = "too_many_attempts";

    /// <summary>
    /// The verifier's code of a certificate of somebody else.
    /// </summary>
    private const string OtherPersonCode = "certificate_other_person";

    /// <summary>
    /// Five keys of other people lock the invitation for an hour.
    /// </summary>
    private static readonly SignInGuardLimits Limits = new(5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <inheritdoc />
    public async Task<Result<ExternalSession>> HandleAsync(IdentifyExternalSignerCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var invited = found.Value;
        var european = invited.Signer.IsEuropean;
        if (challenges.Read(request.Challenge) is not { } challenge || challenge.InvitationId != invited.Invitation.Id || european != (challenge.Format is not null))
        {
            return ExternalChallenges.Invalid();
        }

        if (european && invitations.CheckEuropean(named: true, invited.Document.SignatureInternational) is { } off)
        {
            return off;
        }

        if (Decode(request.Signature) is not { } signature)
        {
            return Error.Validation(Texts.T("Не вдалося прочитати файл підпису. Підпишіть ще раз."), "signature_unreadable");
        }

        if (european && IsUnsigned(challenge, signature))
        {
            return Error.Validation(Texts.T("У цьому файлі ще немає підпису. Підпишіть заяву у своїй програмі й надішліть підписаний файл."), "signature_unreadable");
        }

        // What was signed: the statement as the browser signed it, or the very file the person took away to sign.
        if ((european ? EuropeanStatementOf(challenge, signature) : ExternalChallenges.DataOf(challenge)) is not { } statement)
        {
            return Error.Validation(Texts.T("Підписано не той файл заяви. Завантажте заяву ще раз, підпишіть її без змін і надішліть підписаний файл."), "signature_document_mismatch");
        }

        // Before the lane: a slow scanner keeps no turn of the signatures.
        var upload = new FileUpload(new MemoryStream(signature, writable: false), string.Empty, string.Empty, signature.Length);
        if (await scan.RefuseAsync(upload, "external-proof", AuditTrail.Organization, cancellationToken) is { } refused)
        {
            return refused;
        }

        using var turn = await checks.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте підписати трохи пізніше."), ErrorType.Unavailable);
        }

        // From here on the client cancels nothing: a guess that was counted stays counted.
        var attempt = await guards.ReserveAsync(SignInGuardStore.ExternalProofKey(invited.Invitation.Id), Limits, CancellationToken.None);
        if (!attempt.Allowed)
        {
            return Locked(attempt.LockedUntil);
        }

        var now = time.GetUtcNow();
        Result<VerifiedSignature> verified;
        try
        {
            verified = european
                ? await VerifyEuropeanAsync(invited.Signer, challenge, statement, signature, now)
                : await verifier.VerifyAsync(
                    new SignatureEvidence(
                        SignatureFormat.CAdES,
                        statement,
                        signature,
                        null,
                        challenge.IssuedAt,
                        now,
                        now,
                        string.Empty,
                        Enveloped: true,
                        AtReceipt: true,
                        Invited: new ExpectedSigner(invited.Signer.TaxNumber, invited.Signer.Edrpou)),
                    CancellationToken.None);
        }
        catch
        {
            await guards.ReleaseAsync(attempt, CancellationToken.None);
            throw;
        }

        if (!verified.IsSuccess && verified.Error.Code == OtherPersonCode)
        {
            await CountAsync(invited, attempt.Locks, now);
            return attempt.Locks
                ? Locked(attempt.LockedUntil)
                : Error.Validation(Texts.T("Цей ключ не належить особі, яку запросили підписати документ. Виберіть свій ключ або зверніться до відправника."), OtherKeyCode);
        }

        await guards.ReleaseAsync(attempt, CancellationToken.None);
        return verified.IsSuccess ? await LetInAsync(invited, verified.Value.Certificate, statement, signature, now) : verified.Error;
    }

    /// <summary>
    /// The statement a person signed in a program of their own: the text an ASiC-E container must hold, or the PDF the
    /// signed file must begin with, byte for byte.
    /// </summary>
    /// <param name="challenge">The statement as the token keeps it.</param>
    /// <param name="signed">The signed file.</param>
    /// <returns>The statement, or <see langword="null"/> when another PDF was signed.</returns>
    private static byte[]? EuropeanStatementOf(ExternalChallenge challenge, byte[] signed)
    {
        if (challenge.Format != SignatureFormat.PAdES)
        {
            return ExternalChallenges.EuropeanDataOf(challenge);
        }

        var isTheFile = challenge is { Length: > 0, Sha256: not null }
            && signed.Length > challenge.Length
            && CryptographicOperations.FixedTimeEquals(SHA256.HashData(signed.AsSpan(0, challenge.Length.Value)), Convert.FromHexString(challenge.Sha256));
        return isTheFile ? signed[..challenge.Length!.Value] : null;
    }

    /// <summary>
    /// Tells whether the person sent the PDF of the statement back as it came, without a signature.
    /// </summary>
    /// <param name="challenge">The statement as the token keeps it.</param>
    /// <param name="sent">The file that was sent.</param>
    /// <returns>Whether it is the statement itself.</returns>
    private static bool IsUnsigned(ExternalChallenge challenge, byte[] sent)
        => challenge is { Format: SignatureFormat.PAdES, Sha256: not null }
            && sent.Length == challenge.Length
            && CryptographicOperations.FixedTimeEquals(SHA256.HashData(sent), Convert.FromHexString(challenge.Sha256));

    /// <summary>
    /// Reads the signature.
    /// </summary>
    /// <param name="base64">Its text.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    private static byte[]? Decode(string base64)
        => Base64.IsValid(base64) && Convert.FromBase64String(base64) is { Length: > 0 } bytes ? bytes : null;

    /// <summary>
    /// Verifies a statement signed with a certificate issued in the EU: in the format of the route, judged at its receipt,
    /// by the identifier the author named; the trust in its issuer is the European validation service's conclusion.
    /// </summary>
    /// <param name="signer">The person's place on the route.</param>
    /// <param name="challenge">The statement as the token keeps it.</param>
    /// <param name="statement">The statement's bytes.</param>
    /// <param name="signed">The signed file.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The verified signature, or the refusal.</returns>
    private async Task<Result<VerifiedSignature>> VerifyEuropeanAsync(InvitedSigner signer, ExternalChallenge challenge, byte[] statement, byte[] signed, DateTimeOffset now)
    {
        var verified = await europeanVerifier.VerifyAsync(
            new SignatureEvidence(
                challenge.Format ?? SignatureFormat.PAdES,
                statement,
                signed,
                null,
                challenge.IssuedAt,
                now,
                now,
                string.Empty,
                AtReceipt: true,
                International: true,
                Invited: new ExpectedSigner(null, null, EuropeanIdentifier: signer.EuropeanIdentifier)),
            CancellationToken.None);
        return verified.IsSuccess ? verified.Value.Signature : verified.Error;
    }

    /// <summary>
    /// The refusal while the invitation is locked.
    /// </summary>
    /// <param name="until">The end of the lock.</param>
    /// <returns>The error.</returns>
    private Error Locked(DateTimeOffset? until) => new(
        LockedCode,
        Texts.T("За цим запрошенням кілька разів показали чужий ключ. Спробуйте ще раз за годину."),
        ErrorType.TooManyRequests)
    {
        RetryAfter = until is { } end && end > time.GetUtcNow() ? end - time.GetUtcNow() : Limits.Lockout,
    };

    /// <summary>
    /// Records a key of somebody else; too many of them end the invitation.
    /// </summary>
    /// <param name="invited">The invitation.</param>
    /// <param name="locks">Whether this one locked it.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>A task.</returns>
    private async Task CountAsync(ExternalCase invited, bool locks, DateTimeOffset now)
    {
        var signer = invited.Signer.Id;
        var ended = invited.Invitation.CountFailedProof(now);
        invitations.Record(AuditActions.ExternalIdentificationFailed, invited.Document, signer);
        if (locks)
        {
            invitations.Record(AuditActions.ExternalLocked, invited.Document, signer);
        }

        if (ended)
        {
            invitations.Record(AuditActions.ExternalInvitationRevoked, invited.Document, signer);
        }

        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The invitation changed at this very moment (a new code, its end): the guard has counted the attempt anyway.
            db.DiscardChanges();
            audit.Discard();
        }
    }

    /// <summary>
    /// Keeps the evidence and lets the person in.
    /// </summary>
    /// <param name="invited">The invitation.</param>
    /// <param name="certificate">The certificate of the key.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="signature">The signature over it.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The visit of a person who proved who they are.</returns>
    private async Task<Result<ExternalSession>> LetInAsync(ExternalCase invited, SignerCertificate certificate, byte[] statement, byte[] signature, DateTimeOffset now)
    {
        invited.Invitation.Identify(certificate.IssuerName, certificate.SerialNumber, now);
        db.Set<ExternalProof>().Add(new ExternalProof(invited.Invitation, statement, signature, now));
        invitations.Record(AuditActions.ExternalIdentified, invited.Document, invited.Signer.Id);
        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.DiscardChanges();
            audit.Discard();
            return ExternalDesk.Closed();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, ExternalProof.StatementHashIndex))
        {
            db.DiscardChanges();
            audit.Discard();
            return ExternalChallenges.Invalid();
        }

        return ExternalSessions.Of(accessor.HttpContext) is { } session ? session with { ProvenAs = invited.Signer.Name, SeenAt = now } : ExternalDesk.Closed();
    }
}
