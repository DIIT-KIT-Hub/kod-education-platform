using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// A person to turn to at a counterparty.
/// </summary>
public sealed class CounterpartyContact : Entity
{
    /// <summary>
    /// Maximum length of the full name.
    /// </summary>
    public const int FullNameMaxLength = 200;

    /// <summary>
    /// Maximum length of the position.
    /// </summary>
    public const int PositionMaxLength = 200;

    /// <summary>
    /// Maximum length of the e-mail address.
    /// </summary>
    public const int EmailMaxLength = User.EmailMaxLength;

    /// <summary>
    /// Maximum length of the phone.
    /// </summary>
    public const int PhoneMaxLength = 32;

    /// <summary>
    /// Maximum length of the note.
    /// </summary>
    public const int NoteMaxLength = 300;

    /// <summary>
    /// Initializes a new instance of the <see cref="CounterpartyContact"/> class.
    /// </summary>
    /// <param name="counterpartyId">The counterparty.</param>
    /// <param name="order">The place in the list, from 1.</param>
    /// <param name="data">The contact, checked by <see cref="Read"/>.</param>
    internal CounterpartyContact(Guid counterpartyId, int order, CounterpartyContactData data)
    {
        CounterpartyId = counterpartyId;
        Order = order;
        FullName = data.FullName ?? string.Empty;
        JobTitle = data.Position;
        Email = data.Email;
        Phone = data.Phone;
        Note = data.Note;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CounterpartyContact"/> class for EF Core materialization.
    /// </summary>
    private CounterpartyContact() => FullName = string.Empty;

    /// <summary>
    /// Gets the counterparty.
    /// </summary>
    public Guid CounterpartyId { get; private set; }

    /// <summary>
    /// Gets the place in the list, from 1.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets the full name.
    /// </summary>
    public string FullName { get; private set; }

    /// <summary>
    /// Gets the position the person holds there.
    /// </summary>
    public string? JobTitle { get; private set; }

    /// <summary>
    /// Gets the e-mail address.
    /// </summary>
    public string? Email { get; private set; }

    /// <summary>
    /// Gets the phone.
    /// </summary>
    public string? Phone { get; private set; }

    /// <summary>
    /// Gets the note.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// Checks and normalizes a contact.
    /// </summary>
    /// <param name="data">The contact as it was given.</param>
    /// <returns>The contact to keep.</returns>
    /// <exception cref="DomainException">A value is not acceptable.</exception>
    public static CounterpartyContactData Read(CounterpartyContactData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var email = string.IsNullOrWhiteSpace(data.Email) ? null : EmailAddress.Normalize(data.Email) ?? throw new DomainException(EmailAddress.Refusal(data.Email));
        return new CounterpartyContactData(
            Guard.Text(data.FullName, FullNameMaxLength, "Контактна особа"),
            Guard.OptionalText(data.Position, PositionMaxLength, "Посада"),
            email,
            Guard.OptionalText(data.Phone, PhoneMaxLength, "Телефон"),
            Guard.OptionalText(data.Note, NoteMaxLength, "Примітка"));
    }

    /// <summary>
    /// The contact as data.
    /// </summary>
    /// <returns>The data.</returns>
    public CounterpartyContactData ToData() => new(FullName, JobTitle, Email, Phone, Note);
}
