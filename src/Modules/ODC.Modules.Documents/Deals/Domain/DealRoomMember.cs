using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A person in a deal room: one row per person and room. Whoever left keeps the row, so the timeline can name them, and a
/// person let in again begins anew (<see cref="JoinedAt"/>).
/// </summary>
public sealed class DealRoomMember
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomMember"/> class.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="userId">The person.</param>
    /// <param name="role">What they do in it.</param>
    /// <param name="admittedById">Who let them in.</param>
    /// <param name="moment">The current moment.</param>
    public DealRoomMember(Guid roomId, Guid userId, DealRoomRole role, Guid admittedById, DateTimeOffset moment)
    {
        RoomId = roomId;
        UserId = userId;
        Role = role;
        AdmittedById = admittedById;
        JoinedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomMember"/> class for EF Core materialization.
    /// </summary>
    private DealRoomMember()
    {
    }

    /// <summary>
    /// Gets the room.
    /// </summary>
    public Guid RoomId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the person's profile.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets what they do in the room.
    /// </summary>
    public DealRoomRole Role { get; private set; }

    /// <summary>
    /// Gets when they were let in last: they see nothing that happened in the room before.
    /// </summary>
    public DateTimeOffset JoinedAt { get; private set; }

    /// <summary>
    /// Gets who let them in last.
    /// </summary>
    public Guid AdmittedById { get; private set; }

    /// <summary>
    /// Gets the profile of whoever let them in.
    /// </summary>
    public Member? AdmittedBy { get; private set; }

    /// <summary>
    /// Gets when they left or were taken out; <see langword="null"/> while they are in the room.
    /// </summary>
    public DateTimeOffset? LeftAt { get; private set; }

    /// <summary>
    /// Changes what they do in the room.
    /// </summary>
    /// <param name="role">The role.</param>
    public void Take(DealRoomRole role) => Role = role;

    /// <summary>
    /// Ends their time in the room.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void Leave(DateTimeOffset moment) => LeftAt ??= moment;

    /// <summary>
    /// Lets them in again.
    /// </summary>
    /// <param name="role">What they do in it.</param>
    /// <param name="admittedById">Who lets them in.</param>
    /// <param name="moment">The current moment.</param>
    public void Return(DealRoomRole role, Guid admittedById, DateTimeOffset moment)
    {
        LeftAt = null;
        Role = role;
        AdmittedById = admittedById;
        JoinedAt = moment;
    }
}
