using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// A deal room: the people of several organizations around the documents of one deal. It belongs to one organization, whose
/// documents it holds; the others take part as its guests.
/// </summary>
public sealed class DealRoom : AuditableEntity
{
    /// <summary>
    /// The longest name: the chat of the room is called the same (<c>Chat.TitleMaxLength</c>).
    /// </summary>
    public const int NameMaxLength = 120;

    /// <summary>
    /// The longest description.
    /// </summary>
    public const int DescriptionMaxLength = 2000;

    /// <summary>
    /// How many rooms of an organization may be open at once.
    /// </summary>
    public const int MaxOpen = 500;

    /// <summary>
    /// How many people a room may have.
    /// </summary>
    public const int MaxMembers = 50;

    /// <summary>
    /// How many counterparties a room may name.
    /// </summary>
    public const int MaxCounterparties = 10;

    /// <summary>
    /// The counterparties.
    /// </summary>
    private readonly List<DealRoomCounterparty> _counterparties = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoom"/> class.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">The description.</param>
    /// <param name="unitId">The unit that leads the deal.</param>
    /// <param name="createdById">Who creates the room.</param>
    public DealRoom(string? name, string? description, Guid unitId, Guid createdById)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва угоди");
        Description = Guard.OptionalText(description, DescriptionMaxLength, "Опис угоди");
        OrganizationUnitId = unitId;
        CreatedById = createdById;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoom"/> class for EF Core materialization.
    /// </summary>
    private DealRoom() => Name = string.Empty;

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the description.
    /// </summary>
    [AuditMask]
    public string? Description { get; private set; }

    /// <summary>
    /// Gets the unit that leads the deal: whoever keeps the deals there sees the room.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets who created the room.
    /// </summary>
    public Guid CreatedById { get; private set; }

    /// <summary>
    /// Gets the chat of the room (module Communication).
    /// </summary>
    public Guid ChatId { get; private set; }

    /// <summary>
    /// Gets where the room is in its life.
    /// </summary>
    public DealRoomState State { get; private set; }

    /// <summary>
    /// Gets when the room was closed, or put into the archive while it was open.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets the counterparties of the deal.
    /// </summary>
    public IReadOnlyCollection<DealRoomCounterparty> Counterparties => _counterparties;

    /// <summary>
    /// Names the chat of the room.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    public void TalkIn(Guid chatId) => ChatId = chatId;

    /// <summary>
    /// Changes the name and the description.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">The description.</param>
    public void Describe(string? name, string? description)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва угоди");
        Description = Guard.OptionalText(description, DescriptionMaxLength, "Опис угоди");
    }

    /// <summary>
    /// Replaces the counterparties; those that stay keep their rows.
    /// </summary>
    /// <param name="counterparties">The counterparties.</param>
    /// <exception cref="DomainException">There are too many.</exception>
    public void SetCounterparties(IReadOnlyCollection<Guid> counterparties)
    {
        ArgumentNullException.ThrowIfNull(counterparties);
        var chosen = counterparties.Distinct().ToList();
        if (chosen.Count > MaxCounterparties)
        {
            throw new DomainException(Texts.T("Угода може мати не більше {0} контрагентів.", MaxCounterparties));
        }

        _counterparties.RemoveAll(c => !chosen.Contains(c.CounterpartyId));
        _counterparties.AddRange(chosen.Where(id => !_counterparties.Exists(c => c.CounterpartyId == id)).ToList().ConvertAll(id => new DealRoomCounterparty(Id, id)));
    }

    /// <summary>
    /// Moves the room to another state.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="moment">The current moment.</param>
    /// <exception cref="DomainException">A room in the archive is opened before it is closed.</exception>
    public void MoveTo(DealRoomState state, DateTimeOffset moment)
    {
        if (State == DealRoomState.Archived && state == DealRoomState.Closed)
        {
            throw new DomainException(Texts.T("Угода в архіві. Спершу відкрийте її знову."));
        }

        ClosedAt = state == DealRoomState.Open ? null : ClosedAt ?? moment;
        State = state;
    }
}
