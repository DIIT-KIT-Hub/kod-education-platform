using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A counterparty of the directory a deal is made with.
/// </summary>
public sealed class DealRoomCounterparty : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomCounterparty"/> class.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="counterpartyId">The counterparty.</param>
    internal DealRoomCounterparty(Guid roomId, Guid counterpartyId)
    {
        RoomId = roomId;
        CounterpartyId = counterpartyId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomCounterparty"/> class for EF Core materialization.
    /// </summary>
    private DealRoomCounterparty()
    {
    }

    /// <summary>
    /// Gets the room.
    /// </summary>
    public Guid RoomId { get; private set; }

    /// <summary>
    /// Gets the counterparty.
    /// </summary>
    public Guid CounterpartyId { get; private set; }

    /// <summary>
    /// Gets the counterparty itself.
    /// </summary>
    public Counterparty? Counterparty { get; private set; }
}
