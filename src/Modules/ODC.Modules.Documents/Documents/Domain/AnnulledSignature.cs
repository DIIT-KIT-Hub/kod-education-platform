using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A signature that no longer counts because the author changed the document after it was made (a new file, or the
/// signer taken off the route). It is kept with its file and the version of the document it signed, so the cabinet
/// never loses the evidence of what someone signed.
/// </summary>
public sealed class AnnulledSignature : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AnnulledSignature"/> class.
    /// </summary>
    /// <param name="signature">The signature that no longer counts.</param>
    /// <param name="signedFile">The document file the signature was made on.</param>
    /// <param name="reason">Why it no longer counts.</param>
    /// <param name="annulledAt">When it stopped counting.</param>
    internal AnnulledSignature(DocumentSignature signature, StoredFile signedFile, AnnulmentReason reason, DateTimeOffset annulledAt)
    {
        DocumentId = signature.DocumentId;
        UserId = signature.UserId;
        InvitedSignerId = signature.InvitedSignerId;
        InvitedName = signature.InvitedName;
        ActedForUserId = signature.ActedForUserId;
        Format = signature.Format;
        Packaging = signature.Packaging;
        Level = signature.Level;
        File = signature.File;
        Certificate = signature.Certificate;
        SignedAt = signature.SignedAt;
        Check = signature.Check;
        Kind = signature.Kind;
        OrganizationCode = signature.OrganizationCode;
        OrganizationName = signature.OrganizationName;
        SignedFile = signedFile;
        Reason = reason;
        AnnulledAt = annulledAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AnnulledSignature"/> class for EF Core.
    /// </summary>
    private AnnulledSignature()
    {
        File = null!;
        SignedFile = null!;
        Certificate = null!;
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the signer's user identifier; <see langword="null"/> for a person without an account.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the step of the person without an account who signed (<see cref="DocumentSignature.InvitedSignerId"/>).
    /// </summary>
    public Guid? InvitedSignerId { get; private set; }

    /// <summary>
    /// Gets the name of the person without an account, from the certificate of their key.
    /// </summary>
    public string? InvitedName { get; private set; }

    /// <summary>
    /// Gets who signed: the user, or the step of the person without an account.
    /// </summary>
    public Guid SignerId => UserId ?? InvitedSignerId ?? Guid.Empty;

    /// <summary>
    /// Gets the name of the signer (of a user, when <see cref="User"/> is loaded).
    /// </summary>
    public string SignerName => InvitedName ?? User?.FullName ?? string.Empty;

    /// <summary>
    /// Gets the signer.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the participant in whose place the signer signed as their substitute, if they did.
    /// </summary>
    public Guid? ActedForUserId { get; private set; }

    /// <summary>
    /// Gets the person of <see cref="ActedForUserId"/>.
    /// </summary>
    public Member? ActedForUser { get; private set; }

    /// <summary>
    /// Gets the signature format.
    /// </summary>
    public SignatureFormat Format { get; private set; }

    /// <summary>
    /// Gets whether the data is embedded in the signature.
    /// </summary>
    public SignaturePackaging Packaging { get; private set; }

    /// <summary>
    /// Gets the signature level.
    /// </summary>
    public string? Level { get; private set; }

    /// <summary>
    /// Gets the stored signature file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the document file the signature was made on.
    /// </summary>
    public StoredFile SignedFile { get; private set; }

    /// <summary>
    /// Gets the signer's certificate data.
    /// </summary>
    public SignerCertificate Certificate { get; private set; }

    /// <summary>
    /// Gets the signing time.
    /// </summary>
    public DateTimeOffset SignedAt { get; private set; }

    /// <summary>
    /// Gets who verified the signature when it was received.
    /// </summary>
    public SignatureCheck Check { get; private set; }

    /// <summary>
    /// Gets whether it is the signer's own signature or the seal of an organization.
    /// </summary>
    public SignatureKind Kind { get; private set; }

    /// <summary>
    /// Gets the code (ЄДРПОУ) the certificate of a seal names; <see langword="null"/> for a signature.
    /// </summary>
    public string? OrganizationCode { get; private set; }

    /// <summary>
    /// Gets the name of the organization the certificate of a seal was issued to; <see langword="null"/> for a signature.
    /// </summary>
    public string? OrganizationName { get; private set; }

    /// <summary>
    /// Gets why the signature no longer counts.
    /// </summary>
    public AnnulmentReason Reason { get; private set; }

    /// <summary>
    /// Gets when the signature stopped counting.
    /// </summary>
    public DateTimeOffset AnnulledAt { get; private set; }
}
