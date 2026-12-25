using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A qualified electronic signature created in the signer's browser and attached to a document.
/// The server never sees the private key or its password; it only stores the resulting signature.
/// </summary>
public sealed class DocumentSignature : Entity
{
    /// <summary>
    /// The longest level kept of a signature (<see cref="Level"/>; an annulled signature's and a signed file's too).
    /// </summary>
    public const int LevelMaxLength = 32;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentSignature"/> class.
    /// </summary>
    /// <param name="documentId">The document identifier.</param>
    /// <param name="userId">The signer's user identifier.</param>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">Whether the data is embedded in the signature.</param>
    /// <param name="level">The signature level the server found in the signature (e.g. <c>B-LT</c>).</param>
    /// <param name="keyMedia">The type of the key storage.</param>
    /// <param name="file">The stored signature file.</param>
    /// <param name="certificate">The signer's certificate data.</param>
    /// <param name="signedAt">The signing time (from the time-stamp when available).</param>
    /// <param name="createdAt">The moment the signature was received.</param>
    /// <param name="check">Who verified the signature when it was received.</param>
    /// <param name="baseSignatureId">The signature whose file this one was added to (cumulative formats).</param>
    /// <param name="signedFileSha256">The SHA-256 of the document file the signature was made on.</param>
    /// <param name="actedForUserId">The participant in whose place a substitute signs, or <see langword="null"/>.</param>
    /// <param name="invited">The person without an account who signs, or <see langword="null"/> for a user.</param>
    /// <param name="seal">The organization whose seal it is, or <see langword="null"/> for a person's signature.</param>
    internal DocumentSignature(
        Guid documentId,
        Guid userId,
        SignatureFormat format,
        SignaturePackaging packaging,
        string? level,
        KeyMediaType keyMedia,
        StoredFile file,
        SignerCertificate certificate,
        DateTimeOffset signedAt,
        DateTimeOffset createdAt,
        SignatureCheck check,
        Guid? baseSignatureId,
        string signedFileSha256,
        Guid? actedForUserId = null,
        InvitedSigner? invited = null,
        SealOwner? seal = null)
    {
        DocumentId = documentId;
        UserId = invited is null ? userId : null;
        InvitedSignerId = invited?.Id;
        InvitedName = invited is null ? null : NameOf(certificate, invited);
        Format = format;
        Packaging = packaging;
        Level = Guard.OptionalText(level, LevelMaxLength, "Рівень підпису");
        KeyMedia = keyMedia;
        File = file;
        Certificate = certificate;
        SignedAt = signedAt;
        CreatedAt = createdAt;
        Check = check;
        BaseSignatureId = baseSignatureId;
        SignedFileSha256 = signedFileSha256;
        ActedForUserId = actedForUserId;
        if (seal is not null)
        {
            (Kind, OrganizationCode, OrganizationName) = (SignatureKind.Seal, seal.Code, seal.Name);
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentSignature"/> class for EF Core materialization.
    /// </summary>
    private DocumentSignature()
    {
        File = null!;
        Certificate = null!;
        SignedFileSha256 = string.Empty;
    }

    /// <summary>
    /// Gets the signature whose file this one was added to, or <see langword="null"/> for the first signature and for
    /// independent (XAdES) signatures. The file of a cumulative signature holds this signature and all earlier ones.
    /// </summary>
    public Guid? BaseSignatureId { get; private set; }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the signer's user identifier: whose key, certificate and taxpayer number the signature is of;
    /// <see langword="null"/> for a person without an account.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the signer.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the step of the person without an account who signed (<see cref="InvitedSigner"/>); <see langword="null"/> for
    /// a user. No foreign key: the signature outlives the step.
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
    /// Gets the participant of the route in whose place the signer signed as their substitute; <see langword="null"/> for
    /// a signature on the signer's own step.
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
    /// Gets a value indicating whether the data is embedded in the signature.
    /// </summary>
    public SignaturePackaging Packaging { get; private set; }

    /// <summary>
    /// Gets the signature level the server found in the signature (e.g. <c>B-B</c>, <c>B-T</c>, <c>B-LT</c>, <c>B-LTA</c>),
    /// never the one the browser named.
    /// </summary>
    public string? Level { get; private set; }

    /// <summary>
    /// Gets the type of the key storage.
    /// </summary>
    public KeyMediaType KeyMedia { get; private set; }

    /// <summary>
    /// Gets the stored signature file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the signer's certificate data.
    /// </summary>
    public SignerCertificate Certificate { get; private set; }

    /// <summary>
    /// Gets the signing time.
    /// </summary>
    public DateTimeOffset SignedAt { get; private set; }

    /// <summary>
    /// Gets the moment the signature was received by the server.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets who verified the signature when it was received: the server, or only the signer's browser.
    /// </summary>
    public SignatureCheck Check { get; private set; }

    /// <summary>
    /// Gets the SHA-256 (hexadecimal) of the document file the signature was made on and verified against.
    /// </summary>
    public string SignedFileSha256 { get; private set; }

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
    /// Gets the participant whose step of the route the signature fulfils.
    /// </summary>
    internal Guid StepUserId => ActedForUserId ?? SignerId;

    /// <summary>
    /// What a person without an account is called: by the certificate the server verified, else as the author wrote.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="invited">The step.</param>
    /// <returns>The name.</returns>
    private static string NameOf(SignerCertificate certificate, InvitedSigner invited)
    {
        var name = string.IsNullOrWhiteSpace(certificate.SubjectFullName) ? invited.Name : certificate.SubjectFullName.Trim();
        return name.Length > Invitee.NameMaxLength ? name[..Invitee.NameMaxLength] : name;
    }
}
