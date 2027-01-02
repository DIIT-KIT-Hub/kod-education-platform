namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A document in a deal room: a main one, which its annexes follow. The room opens it to its members for reading, as it was
/// last sent; one never sent only when <see cref="ShowsDraft"/> says so.
/// </summary>
public sealed class DealRoomDocument
{
    /// <summary>
    /// How many documents a room may hold.
    /// </summary>
    public const int MaxPerRoom = 200;

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomDocument"/> class.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="documentId">The main document.</param>
    /// <param name="addedById">Who adds it.</param>
    /// <param name="position">Its place in the room, from 1.</param>
    /// <param name="moment">The current moment.</param>
    public DealRoomDocument(Guid roomId, Guid documentId, Guid addedById, int position, DateTimeOffset moment)
    {
        RoomId = roomId;
        DocumentId = documentId;
        AddedById = addedById;
        Position = position;
        AddedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomDocument"/> class for EF Core materialization.
    /// </summary>
    private DealRoomDocument()
    {
    }

    /// <summary>
    /// Gets the room.
    /// </summary>
    public Guid RoomId { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets who added it.
    /// </summary>
    public Guid AddedById { get; private set; }

    /// <summary>
    /// Gets when it was added: the members are shown nothing that happened around it before.
    /// </summary>
    public DateTimeOffset AddedAt { get; private set; }

    /// <summary>
    /// Gets its place in the room.
    /// </summary>
    public int Position { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the members see the document while it is a draft nobody sent.
    /// </summary>
    public bool ShowsDraft { get; private set; }

    /// <summary>
    /// Moves it to another place in the room.
    /// </summary>
    /// <param name="position">The place.</param>
    public void Place(int position) => Position = position;

    /// <summary>
    /// Shows its draft to the members, or hides it.
    /// </summary>
    /// <param name="shows">Whether they see it.</param>
    public void ShowDraft(bool shows) => ShowsDraft = shows;
}
