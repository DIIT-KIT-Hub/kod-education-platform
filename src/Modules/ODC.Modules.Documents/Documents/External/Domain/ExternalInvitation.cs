using System.Security.Cryptography;
using System.Text;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.External.Domain;

/// <summary>
/// The invitation of a person without an account to sign one sending of one document. Its code is a bearer secret that
/// opens nothing but the question who the person is: only its SHA-256 is kept, and the code itself, encrypted, just until its
/// letter is queued.
/// </summary>
public sealed class ExternalInvitation : Entity
{
    /// <summary>
    /// The letters of one invitation a day, the first one included.
    /// </summary>
    public const int MaxLettersPerDay = 3;

    /// <summary>
    /// The keys of other people after which the invitation ends.
    /// </summary>
    public const int MaxFailedProofs = 20;

    /// <summary>
    /// The length of the hash of the code (SHA-256, hexadecimal).
    /// </summary>
    public const int HashLength = 64;

    /// <summary>
    /// The longest encrypted code.
    /// </summary>
    public const int ProtectedCodeMaxLength = 1024;

    /// <summary>
    /// The longest name of the certificate's issuer.
    /// </summary>
    public const int IssuerMaxLength = 1024;

    /// <summary>
    /// The longest serial number of the certificate.
    /// </summary>
    public const int SerialNumberMaxLength = 128;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalInvitation"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    /// <param name="sentAt">The sending of the document it belongs to.</param>
    /// <param name="invitedById">The author.</param>
    /// <param name="code">The hash of the code and the encrypted code.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="expiresAt">When it ends by itself.</param>
    /// <param name="today">The day in Kyiv.</param>
    internal ExternalInvitation(Guid documentId, Guid invitedSignerId, DateTimeOffset sentAt, Guid invitedById, (string Hash, string Encrypted) code, DateTimeOffset now, DateTimeOffset expiresAt, DateOnly today)
    {
        DocumentId = documentId;
        InvitedSignerId = invitedSignerId;
        SentAt = sentAt;
        InvitedById = invitedById;
        CreatedAt = now;
        CodeHash = code.Hash;
        PendingCode = code.Encrypted;
        ExpiresAt = expiresAt;
        LetterDay = today;
        LettersOfDay = 1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalInvitation"/> class for EF Core materialization.
    /// </summary>
    private ExternalInvitation()
    {
        CodeHash = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the person's place on the route.
    /// </summary>
    public Guid InvitedSignerId { get; private set; }

    /// <summary>
    /// Gets the sending of the document it belongs to (<c>Document.SubmittedAt</c>).
    /// </summary>
    public DateTimeOffset SentAt { get; private set; }

    /// <summary>
    /// Gets the author who invited.
    /// </summary>
    public Guid InvitedById { get; private set; }

    /// <summary>
    /// Gets when it was made.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the code.
    /// </summary>
    [AuditMask]
    public string CodeHash { get; private set; }

    /// <summary>
    /// Gets the encrypted code while its letter is not queued yet: a letter tried again carries the same code.
    /// </summary>
    [AuditMask]
    public string? PendingCode { get; private set; }

    /// <summary>
    /// Gets when it ends by itself.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>
    /// Gets where it stands.
    /// </summary>
    public ExternalInvitationState State { get; private set; }

    /// <summary>
    /// Gets when the last letter was queued.
    /// </summary>
    public DateTimeOffset? LetterAt { get; private set; }

    /// <summary>
    /// Gets the day in Kyiv its last letter counts for.
    /// </summary>
    public DateOnly LetterDay { get; private set; }

    /// <summary>
    /// Gets the letters of that day.
    /// </summary>
    public int LettersOfDay { get; private set; }

    /// <summary>
    /// Gets how many keys of other people were shown with the code.
    /// </summary>
    public int FailedProofs { get; private set; }

    /// <summary>
    /// Gets when the person proved who they are.
    /// </summary>
    public DateTimeOffset? IdentifiedAt { get; private set; }

    /// <summary>
    /// Gets the issuer of the certificate they proved it with: they sign with the same one.
    /// </summary>
    public string? CertificateIssuer { get; private set; }

    /// <summary>
    /// Gets the serial number of that certificate.
    /// </summary>
    public string? CertificateSerialNumber { get; private set; }

    /// <summary>
    /// Gets when they first opened the document.
    /// </summary>
    public DateTimeOffset? OpenedAt { get; private set; }

    /// <summary>
    /// Gets when it ended, by a decision or without one.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the person is still asked for a decision.
    /// </summary>
    public bool IsLive => State is ExternalInvitationState.Pending or ExternalInvitationState.Identified;

    /// <summary>
    /// Whether a hash is the one of the code, compared in constant time.
    /// </summary>
    /// <param name="hash">The hash.</param>
    /// <returns><see langword="true"/> for the code in force.</returns>
    internal bool HasCode(string hash) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes(CodeHash));

    /// <summary>
    /// Whether one more letter may go today.
    /// </summary>
    /// <param name="today">The day in Kyiv.</param>
    /// <returns><see langword="true"/> while the day's letters are not used up.</returns>
    internal bool MaySend(DateOnly today) => LetterDay != today || LettersOfDay < MaxLettersPerDay;

    /// <summary>
    /// Gives the person a new code: the former one, and whoever came with it, is let in no more.
    /// </summary>
    /// <param name="code">The hash of the code and the encrypted code.</param>
    /// <param name="expiresAt">The new end.</param>
    /// <param name="today">The day in Kyiv.</param>
    internal void Renew((string Hash, string Encrypted) code, DateTimeOffset expiresAt, DateOnly today)
    {
        LettersOfDay = LetterDay == today ? LettersOfDay + 1 : 1;
        LetterDay = today;
        CodeHash = code.Hash;
        PendingCode = code.Encrypted;
        ExpiresAt = expiresAt;
        State = ExternalInvitationState.Pending;
        FailedProofs = 0;
        IdentifiedAt = null;
        CertificateIssuer = null;
        CertificateSerialNumber = null;
        EndedAt = null;
    }

    /// <summary>
    /// Forgets the code once its letter is queued.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void LetterQueued(DateTimeOffset moment)
    {
        PendingCode = null;
        LetterAt = moment;
    }

    /// <summary>
    /// Counts a letter that reminds of the deadline among those of the day. The code and what was proved with it stay.
    /// </summary>
    /// <param name="today">The day in Kyiv.</param>
    internal void CountReminder(DateOnly today)
    {
        LettersOfDay = LetterDay == today ? LettersOfDay + 1 : 1;
        LetterDay = today;
    }

    /// <summary>
    /// Records that the person showed the key the author named.
    /// </summary>
    /// <param name="issuer">The issuer of the certificate.</param>
    /// <param name="serialNumber">Its serial number.</param>
    /// <param name="moment">The current moment.</param>
    internal void Identify(string issuer, string serialNumber, DateTimeOffset moment)
    {
        CertificateIssuer = Cut(issuer, IssuerMaxLength);
        CertificateSerialNumber = Cut(serialNumber, SerialNumberMaxLength);
        IdentifiedAt = moment;
        if (State == ExternalInvitationState.Pending)
        {
            State = ExternalInvitationState.Identified;
        }
    }

    /// <summary>
    /// Counts a key of somebody else; after <see cref="MaxFailedProofs"/> of them an invitation nobody decided on ends.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="true"/> when it ended.</returns>
    internal bool CountFailedProof(DateTimeOffset moment)
    {
        FailedProofs++;
        if (!IsLive || FailedProofs < MaxFailedProofs)
        {
            return false;
        }

        End(ExternalInvitationState.Revoked, moment);
        return true;
    }

    /// <summary>
    /// Records that the document was opened.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="true"/> for the first time.</returns>
    internal bool Open(DateTimeOffset moment)
    {
        if (OpenedAt is not null)
        {
            return false;
        }

        OpenedAt = moment;
        return true;
    }

    /// <summary>
    /// Ends the invitation.
    /// </summary>
    /// <param name="state">How.</param>
    /// <param name="moment">The current moment.</param>
    internal void End(ExternalInvitationState state, DateTimeOffset moment)
    {
        State = state;
        EndedAt = moment;
        PendingCode = null;
    }

    /// <summary>
    /// Whether a certificate is the one the person proved with who they are.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="serialNumber">The serial number.</param>
    /// <returns><see langword="true"/> for the same certificate.</returns>
    internal bool IsProvenWith(string issuer, string serialNumber)
        => CertificateSerialNumber is not null
            && string.Equals(Cut(serialNumber, SerialNumberMaxLength), CertificateSerialNumber, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Cut(issuer, IssuerMaxLength), CertificateIssuer, StringComparison.Ordinal);

    /// <summary>
    /// Cuts a text to its column.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="length">The longest one.</param>
    /// <returns>The text, or its beginning.</returns>
    private static string Cut(string value, int length) => value.Length > length ? value[..length] : value;
}
