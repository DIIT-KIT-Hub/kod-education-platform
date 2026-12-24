using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// An organization or a person the organization exchanges documents with. The public code of a legal entity and the
/// taxpayer number of a person are kept apart: the second is personal data.
/// </summary>
public sealed class Counterparty : AuditableEntity
{
    /// <summary>
    /// Maximum length of the name.
    /// </summary>
    public const int NameMaxLength = 300;

    /// <summary>
    /// Maximum length of the short name.
    /// </summary>
    public const int ShortNameMaxLength = 100;

    /// <summary>
    /// Maximum length of a code as it is typed (the longer of the two kinds, with some white space around).
    /// </summary>
    public const int CodeMaxLength = 16;

    /// <summary>
    /// Maximum length of the address.
    /// </summary>
    public const int AddressMaxLength = 500;

    /// <summary>
    /// Maximum length of the note.
    /// </summary>
    public const int NoteMaxLength = 1000;

    /// <summary>
    /// Maximum length of the text the search reads.
    /// </summary>
    public const int SearchTextMaxLength = NameMaxLength + ShortNameMaxLength + EdrpouCode.Length + 2;

    /// <summary>
    /// How many contacts a counterparty may have.
    /// </summary>
    public const int MaxContacts = 20;

    /// <summary>
    /// The contacts.
    /// </summary>
    private readonly List<CounterpartyContact> _contacts = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Counterparty"/> class.
    /// </summary>
    /// <param name="kind">Who the counterparty is.</param>
    /// <param name="name">The full name.</param>
    /// <param name="code">The code: ЄДРПОУ of a legal entity, else the taxpayer number.</param>
    public Counterparty(CounterpartyKind kind, string? name, string? code)
    {
        Name = string.Empty;
        SearchText = string.Empty;
        IsActive = true;
        Identify(kind, name, null, code);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Counterparty"/> class for EF Core materialization.
    /// </summary>
    private Counterparty()
    {
        Name = string.Empty;
        SearchText = string.Empty;
    }

    /// <summary>
    /// Gets who the counterparty is.
    /// </summary>
    public CounterpartyKind Kind { get; private set; }

    /// <summary>
    /// Gets the full name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the short name.
    /// </summary>
    public string? ShortName { get; private set; }

    /// <summary>
    /// Gets the code of a legal entity (ЄДРПОУ), which is public.
    /// </summary>
    public string? Edrpou { get; private set; }

    /// <summary>
    /// Gets the taxpayer number of an entrepreneur or a person: personal data, never written into the audit trail.
    /// </summary>
    [AuditMask]
    public string? TaxNumber { get; private set; }

    /// <summary>
    /// Gets the address.
    /// </summary>
    public string? Address { get; private set; }

    /// <summary>
    /// Gets the note.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the counterparty is offered to authors.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets the text the search reads through one index: both names and the public code, never a taxpayer number.
    /// </summary>
    [AuditIgnore]
    public string SearchText { get; private set; }

    /// <summary>
    /// Gets the contacts.
    /// </summary>
    public IReadOnlyList<CounterpartyContact> Contacts => _contacts;

    /// <summary>
    /// Changes what the counterparty is known by.
    /// </summary>
    /// <param name="kind">Who the counterparty is.</param>
    /// <param name="name">The full name.</param>
    /// <param name="shortName">The short name.</param>
    /// <param name="code">The code: ЄДРПОУ of a legal entity, else the taxpayer number.</param>
    /// <exception cref="DomainException">A value is not acceptable.</exception>
    public void Identify(CounterpartyKind kind, string? name, string? shortName, string? code)
    {
        var fullName = Guard.Text(name, NameMaxLength, "Назва контрагента");
        var brief = Guard.OptionalText(shortName, ShortNameMaxLength, "Коротка назва");
        var edrpou = kind == CounterpartyKind.LegalEntity ? EdrpouCode.Read(code) : null;
        var taxNumber = kind == CounterpartyKind.LegalEntity ? null : ODC.Platform.Shared.Domain.Users.TaxNumber.Normalize(code);
        if (kind == CounterpartyKind.Entrepreneur && taxNumber is null)
        {
            throw new DomainException(Texts.T("Вкажіть РНОКПП підприємця."));
        }

        Kind = kind;
        Name = fullName;
        ShortName = brief;
        Edrpou = edrpou;
        TaxNumber = taxNumber;
        SearchText = string.Join(' ', new[] { fullName, brief, edrpou }.Where(static t => t is not null));
    }

    /// <summary>
    /// Changes the address and the note.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="note">The note.</param>
    /// <exception cref="DomainException">A value is too long.</exception>
    public void Describe(string? address, string? note)
    {
        Address = Guard.OptionalText(address, AddressMaxLength, "Адреса");
        Note = Guard.OptionalText(note, NoteMaxLength, "Примітка");
    }

    /// <summary>
    /// Replaces the contacts as a whole; the same ones in the same order change nothing.
    /// </summary>
    /// <param name="contacts">The contacts in their order.</param>
    /// <returns>Whether anything changed.</returns>
    /// <exception cref="DomainException">There are too many, or a value is not acceptable.</exception>
    public bool SetContacts(IReadOnlyList<CounterpartyContactData> contacts)
    {
        ArgumentNullException.ThrowIfNull(contacts);
        if (contacts.Count > MaxContacts)
        {
            throw new DomainException(Texts.T("Контрагент може мати не більше {0} контактних осіб.", MaxContacts));
        }

        var kept = contacts.Select(CounterpartyContact.Read).ToList();
        if (_contacts.OrderBy(static c => c.Order).Select(static c => c.ToData()).SequenceEqual(kept))
        {
            return false;
        }

        _contacts.Clear();
        _contacts.AddRange(kept.Select((data, index) => new CounterpartyContact(Id, index + 1, data)));
        return true;
    }

    /// <summary>
    /// Offers the counterparty to authors, or stops offering it: the documents that name it keep it.
    /// </summary>
    /// <param name="active">Whether it is offered.</param>
    public void SetActive(bool active) => IsActive = active;
}
