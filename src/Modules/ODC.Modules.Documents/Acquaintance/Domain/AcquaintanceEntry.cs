using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// A person of a round. The entry opens the document to them while the round asks, and for good once they acknowledged it.
/// It keeps the position they held when they were added: the sheet is evidence, and people move.
/// </summary>
[AuditBrief]
public sealed class AcquaintanceEntry : Entity
{
    /// <summary>
    /// The length of a SHA-256 in hexadecimal.
    /// </summary>
    public const int Sha256Length = 64;

    /// <summary>
    /// The longest name of a unit or a position.
    /// </summary>
    public const int PlaceMaxLength = 256;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceEntry"/> class that waits.
    /// </summary>
    /// <param name="round">The round.</param>
    /// <param name="person">The person with their position.</param>
    /// <param name="batch">The batch they are told with.</param>
    /// <param name="now">The current moment.</param>
    internal AcquaintanceEntry(AcquaintanceRound round, AcquaintanceRecipient person, int batch, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(person);
        RoundId = round.Id;
        DocumentId = round.DocumentId;
        MemberId = person.MemberId;
        UnitId = person.UnitId;
        UnitName = Cut(person.UnitName);
        Position = Cut(person.Position);
        Batch = batch;
        AddedAt = now;
        State = AcquaintanceEntryState.Pending;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceEntry"/> class for EF Core materialization.
    /// </summary>
    private AcquaintanceEntry()
    {
    }

    /// <summary>
    /// Gets the round.
    /// </summary>
    public Guid RoundId { get; private set; }

    /// <summary>
    /// Gets the document of the round, kept here so that what a person sees is found by one index.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Guid MemberId { get; private set; }

    /// <summary>
    /// Gets the person's profile.
    /// </summary>
    public Member? Member { get; private set; }

    /// <summary>
    /// Gets the unit of the position they held (no foreign key: the unit may be deleted later).
    /// </summary>
    public Guid? UnitId { get; private set; }

    /// <summary>
    /// Gets the name of that unit.
    /// </summary>
    public string? UnitName { get; private set; }

    /// <summary>
    /// Gets their title there, or the stored name of the role.
    /// </summary>
    public string? Position { get; private set; }

    /// <summary>
    /// Gets the batch the person was added with.
    /// </summary>
    public int Batch { get; private set; }

    /// <summary>
    /// Gets when they were added.
    /// </summary>
    public DateTimeOffset AddedAt { get; private set; }

    /// <summary>
    /// Gets whether they acknowledged the document.
    /// </summary>
    public AcquaintanceEntryState State { get; private set; }

    /// <summary>
    /// Gets when they did.
    /// </summary>
    public DateTimeOffset? AcknowledgedAt { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the document's file they acknowledged.
    /// </summary>
    public string? FileSha256 { get; private set; }

    /// <summary>
    /// Gets the signature of the acknowledgement, when the round requires one.
    /// </summary>
    public AcquaintanceSignature? Signature { get; private set; }

    /// <summary>
    /// Records the acknowledgement.
    /// </summary>
    /// <param name="fileSha256">The digest of the file the person was shown.</param>
    /// <param name="now">The current moment.</param>
    internal void Acknowledge(string fileSha256, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileSha256);
        State = AcquaintanceEntryState.Acknowledged;
        AcknowledgedAt = now;
        FileSha256 = fileSha256;
    }

    /// <summary>
    /// Cuts a name to the length of its column.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The name, shorter when it has to be.</returns>
    private static string? Cut(string? name) => name is { Length: > PlaceMaxLength } ? name[..PlaceMaxLength] : name;
}
