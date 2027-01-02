using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A file a member of a deal room offers. It is no document: a lead makes one of it or declines it, and one nobody decided
/// on in time is deleted with its file.
/// </summary>
public sealed class DealRoomOffer : Entity
{
    /// <summary>
    /// How many files of a room may wait for a decision.
    /// </summary>
    public const int MaxPending = 20;

    /// <summary>
    /// How many bytes the waiting files of a room may take together.
    /// </summary>
    public const long MaxPendingBytes = 200L * 1024 * 1024;

    /// <summary>
    /// The longest reason of a refusal.
    /// </summary>
    public const int ReasonMaxLength = 1000;

    /// <summary>
    /// How long a file waits for a decision.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    /// <summary>
    /// How long a lead who is making a document of the file holds it: another decision waits until then.
    /// </summary>
    public static readonly TimeSpan DecisionLease = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomOffer"/> class.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="contentType">Its media type, by its extension.</param>
    /// <param name="storageKey">Where it is stored.</param>
    /// <param name="size">Its size in bytes.</param>
    /// <param name="sha256">The SHA-256 of its content.</param>
    /// <param name="submittedById">Who offers it.</param>
    /// <param name="moment">The current moment.</param>
    public DealRoomOffer(Guid roomId, string fileName, string contentType, string storageKey, long size, string sha256, Guid submittedById, DateTimeOffset moment)
    {
        RoomId = roomId;
        FileName = Guard.FileName(fileName, DealRoomEvent.SubjectMaxLength);
        ContentType = contentType;
        StorageKey = storageKey;
        Size = size;
        Sha256 = sha256;
        SubmittedById = submittedById;
        SubmittedAt = moment;
        ExpiresAt = moment + Lifetime;
        State = DealOfferState.Pending;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomOffer"/> class for EF Core materialization.
    /// </summary>
    private DealRoomOffer()
    {
        FileName = string.Empty;
        ContentType = string.Empty;
        Sha256 = string.Empty;
    }

    /// <summary>
    /// Gets the room.
    /// </summary>
    public Guid RoomId { get; private set; }

    /// <summary>
    /// Gets the name of the file.
    /// </summary>
    [AuditMask]
    public string FileName { get; private set; }

    /// <summary>
    /// Gets its media type.
    /// </summary>
    public string ContentType { get; private set; }

    /// <summary>
    /// Gets where the file is stored; <see langword="null"/> once it is decided on: the document has a file of its own.
    /// </summary>
    public string? StorageKey { get; private set; }

    /// <summary>
    /// Gets the size in bytes.
    /// </summary>
    public long Size { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the content.
    /// </summary>
    public string Sha256 { get; private set; }

    /// <summary>
    /// Gets what became of it.
    /// </summary>
    public DealOfferState State { get; private set; }

    /// <summary>
    /// Gets who offered it.
    /// </summary>
    public Guid SubmittedById { get; private set; }

    /// <summary>
    /// Gets the person who offered it.
    /// </summary>
    public Member? SubmittedBy { get; private set; }

    /// <summary>
    /// Gets when it was offered.
    /// </summary>
    public DateTimeOffset SubmittedAt { get; private set; }

    /// <summary>
    /// Gets when it is deleted if nobody decides.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>
    /// Gets until when a lead holds it while its document is made.
    /// </summary>
    public DateTimeOffset? DecidingUntil { get; private set; }

    /// <summary>
    /// Gets who decided.
    /// </summary>
    public Guid? DecidedById { get; private set; }

    /// <summary>
    /// Gets the person who decided.
    /// </summary>
    public Member? DecidedBy { get; private set; }

    /// <summary>
    /// Gets when it was decided.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets why it was declined.
    /// </summary>
    [AuditMask]
    public string? Reason { get; private set; }

    /// <summary>
    /// Gets the document made of it.
    /// </summary>
    public Guid? DocumentId { get; private set; }

    /// <summary>
    /// Writes down the document made of the file.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="userId">Who accepted the file.</param>
    /// <param name="moment">The current moment.</param>
    public void Accept(Guid documentId, Guid userId, DateTimeOffset moment)
    {
        Decide(DealOfferState.Accepted, userId, moment);
        DocumentId = documentId;
    }

    /// <summary>
    /// Refuses the file.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <param name="userId">Who refuses it.</param>
    /// <param name="moment">The current moment.</param>
    public void Decline(string reason, Guid userId, DateTimeOffset moment)
    {
        Reason = Guard.Text(reason, ReasonMaxLength, "Причина");
        Decide(DealOfferState.Declined, userId, moment);
    }

    /// <summary>
    /// Forgets what people typed: the name of the file and the reason of its refusal.
    /// </summary>
    /// <param name="name">What stands in place of the name.</param>
    public void Erase(string name)
    {
        FileName = name;
        Reason = null;
    }

    /// <summary>
    /// Ends the waiting.
    /// </summary>
    /// <param name="state">What became of the file.</param>
    /// <param name="userId">Who decided.</param>
    /// <param name="moment">The current moment.</param>
    private void Decide(DealOfferState state, Guid userId, DateTimeOffset moment)
    {
        State = state;
        DecidedById = userId;
        DecidedAt = moment;
        DecidingUntil = null;
        StorageKey = null;
    }
}
