using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A line of the timeline of a deal room: what happened to the room itself. What happened to its documents is read from
/// their own history.
/// </summary>
public sealed class DealRoomEvent : Entity
{
    /// <summary>
    /// The longest <see cref="Subject"/>.
    /// </summary>
    public const int SubjectMaxLength = 255;

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomEvent"/> class.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="actorId">Who did it, or <see langword="null"/> for the cabinet itself.</param>
    /// <param name="moment">When.</param>
    public DealRoomEvent(Guid roomId, DealRoomEventKind kind, Guid? actorId, DateTimeOffset moment)
    {
        RoomId = roomId;
        Kind = kind;
        ActorId = actorId;
        Moment = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomEvent"/> class for EF Core materialization.
    /// </summary>
    private DealRoomEvent()
    {
    }

    /// <summary>
    /// Gets the room.
    /// </summary>
    public Guid RoomId { get; private set; }

    /// <summary>
    /// Gets what happened.
    /// </summary>
    public DealRoomEventKind Kind { get; private set; }

    /// <summary>
    /// Gets when.
    /// </summary>
    public DateTimeOffset Moment { get; private set; }

    /// <summary>
    /// Gets who did it; nobody for what the cabinet did by itself.
    /// </summary>
    public Guid? ActorId { get; private set; }

    /// <summary>
    /// Gets the profile of whoever did it.
    /// </summary>
    public Member? Actor { get; private set; }

    /// <summary>
    /// Gets the person it is about: who was let in or taken out, or who offered the file.
    /// </summary>
    public Guid? PersonId { get; init; }

    /// <summary>
    /// Gets the profile of the person it is about.
    /// </summary>
    public Member? Person { get; private set; }

    /// <summary>
    /// Gets the document it is about.
    /// </summary>
    public Guid? DocumentId { get; init; }

    /// <summary>
    /// Gets the name of the offered file it is about.
    /// </summary>
    [AuditMask]
    public string? Subject { get; private set; }

    /// <summary>
    /// Names the offered file.
    /// </summary>
    /// <param name="fileName">The name.</param>
    /// <returns>The event.</returns>
    public DealRoomEvent About(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        Subject = fileName.Length > SubjectMaxLength ? fileName[..SubjectMaxLength] : fileName;
        return this;
    }

    /// <summary>
    /// Forgets the name of the file with the person who gave it.
    /// </summary>
    public void Erase() => Subject = null;
}
