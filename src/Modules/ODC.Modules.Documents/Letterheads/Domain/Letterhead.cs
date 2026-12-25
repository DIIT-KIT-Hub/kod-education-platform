using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Letterheads.Domain;

/// <summary>
/// A letterhead («бланк») of the organization: what is printed above the text of the documents written in the cabinet. It
/// follows the layout of ДСТУ 4163:2020; whether it suits the organization's own instruction is the organization's to check.
/// </summary>
public sealed class Letterhead : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 150;

    /// <summary>
    /// Maximum length of <see cref="HigherBody"/>, <see cref="FullName"/> and <see cref="Address"/>.
    /// </summary>
    public const int LongMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="ShortName"/>, <see cref="Phone"/>, <see cref="Email"/> and <see cref="Website"/>.
    /// </summary>
    public const int ShortMaxLength = 150;

    /// <summary>
    /// Maximum length of <see cref="Unit"/>.
    /// </summary>
    public const int UnitMaxLength = 200;

    /// <summary>
    /// Maximum length of the name of a kind of document.
    /// </summary>
    public const int KindNameMaxLength = 100;

    /// <summary>
    /// How many letterheads a database may have.
    /// </summary>
    public const int MaxLetterheads = 50;

    /// <summary>
    /// Initializes a new instance of the <see cref="Letterhead"/> class.
    /// </summary>
    /// <param name="name">The name it is chosen by.</param>
    /// <param name="content">What it prints.</param>
    public Letterhead(string? name, LetterheadContent content)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва бланка");
        IsActive = true;
        Print(content);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Letterhead"/> class for EF Core materialization.
    /// </summary>
    private Letterhead()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the name it is chosen by (unique whatever its case).
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets what it is for.
    /// </summary>
    public LetterheadKind Kind { get; private set; }

    /// <summary>
    /// Gets where the names stand.
    /// </summary>
    public LetterheadLayout Layout { get; private set; }

    /// <summary>
    /// Gets the higher body.
    /// </summary>
    public string? HigherBody { get; private set; }

    /// <summary>
    /// Gets the full name of the organization (none: the name of the document's organization in the structure).
    /// </summary>
    public string? FullName { get; private set; }

    /// <summary>
    /// Gets the short name.
    /// </summary>
    public string? ShortName { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the unit of the document is printed.
    /// </summary>
    public bool UsesDocumentUnit { get; private set; }

    /// <summary>
    /// Gets a fixed structural unit.
    /// </summary>
    public string? Unit { get; private set; }

    /// <summary>
    /// Gets the name of the kind of document, of a letterhead of one kind only.
    /// </summary>
    public string? KindName { get; private set; }

    /// <summary>
    /// Gets the postal address, of a letter only.
    /// </summary>
    public string? Address { get; private set; }

    /// <summary>
    /// Gets the phone, of a letter only.
    /// </summary>
    public string? Phone { get; private set; }

    /// <summary>
    /// Gets the e-mail address, of a letter only.
    /// </summary>
    public string? Email { get; private set; }

    /// <summary>
    /// Gets the web site, of a letter only.
    /// </summary>
    public string? Website { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a type may choose it. A type that has an inactive one keeps printing on it.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Changes the name and whether a type may choose it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="isActive">Whether it may be chosen.</param>
    public void Describe(string? name, bool isActive)
    {
        Name = Guard.Text(name, NameMaxLength, "Назва бланка");
        IsActive = isActive;
    }

    /// <summary>
    /// Sets what it prints; what its kind does not print is not kept.
    /// </summary>
    /// <param name="content">The content.</param>
    public void Print(LetterheadContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var isLetter = content.Kind == LetterheadKind.Letter;
        Kind = content.Kind;
        Layout = content.Layout;
        HigherBody = Guard.OptionalText(content.HigherBody, LongMaxLength, "Установа вищого рівня");
        FullName = Guard.OptionalText(content.FullName, LongMaxLength, "Повна назва організації");
        ShortName = Guard.OptionalText(content.ShortName, ShortMaxLength, "Скорочена назва організації");
        UsesDocumentUnit = content.UsesDocumentUnit;
        Unit = content.UsesDocumentUnit ? null : Guard.OptionalText(content.Unit, UnitMaxLength, "Структурний підрозділ");
        KindName = content.Kind == LetterheadKind.Specific ? Guard.Text(content.KindName, KindNameMaxLength, "Назва виду на бланку") : null;
        Address = isLetter ? Guard.OptionalText(content.Address, LongMaxLength, "Поштова адреса") : null;
        Phone = isLetter ? Guard.OptionalText(content.Phone, ShortMaxLength, "Телефон") : null;
        Email = isLetter ? Guard.OptionalText(content.Email, ShortMaxLength, "Електронна пошта") : null;
        Website = isLetter ? Guard.OptionalText(content.Website, ShortMaxLength, "Вебсайт") : null;
    }
}
