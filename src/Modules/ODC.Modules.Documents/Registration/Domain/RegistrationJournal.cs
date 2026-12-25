using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// A registration journal of the organization's database: the flow of the documents it takes, how their indexes read and
/// whose documents they are. Its code and flow never change; a built-in one (<see cref="BuiltInRegistrationJournals"/>)
/// keeps its name too.
/// </summary>
public sealed class RegistrationJournal : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Code"/>.
    /// </summary>
    public const int CodeMaxLength = 16;

    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 150;

    /// <summary>
    /// The highest <see cref="SortOrder"/>.
    /// </summary>
    public const int MaxSortOrder = 10_000;

    /// <summary>
    /// How many journals a database may have, the built-in ones too.
    /// </summary>
    public const int MaxJournals = 100;

    /// <summary>
    /// How many units a journal may name.
    /// </summary>
    public const int MaxUnits = 100;

    /// <summary>
    /// The units the journal is limited to.
    /// </summary>
    private readonly List<RegistrationJournalUnit> _units = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournal"/> class: a journal of the organization's own.
    /// </summary>
    /// <param name="code">The stable code; an index may carry it.</param>
    /// <param name="name">The name.</param>
    /// <param name="flow">The flow of the documents it takes.</param>
    public RegistrationJournal(string code, string name, DocumentFlow flow)
    {
        Code = Guard.Code(code, CodeMaxLength);
        Name = Guard.Text(name, NameMaxLength, "Назва");
        Flow = flow;
        IsActive = true;
        IndexTemplate = NumberTemplates.DefaultOfJournal;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournal"/> class: a built-in journal the migration writes.
    /// </summary>
    /// <param name="id">The key, fixed by the release that brings the journal.</param>
    /// <param name="code">The code.</param>
    /// <param name="name">The Ukrainian name (translated when shown).</param>
    /// <param name="flow">The flow.</param>
    /// <param name="indexTemplate">The template of the indexes.</param>
    /// <param name="sortOrder">The place in lists.</param>
    /// <param name="isForAppeals">Whether citizens' appeals are registered in it.</param>
    internal RegistrationJournal(Guid id, string code, string name, DocumentFlow flow, string indexTemplate, int sortOrder, bool isForAppeals = false)
    {
        Id = id;
        Code = code;
        Name = name;
        Flow = flow;
        IndexTemplate = indexTemplate;
        SortOrder = sortOrder;
        IsActive = true;
        IsBuiltIn = true;
        IsForAppeals = isForAppeals;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationJournal"/> class for EF Core materialization.
    /// </summary>
    private RegistrationJournal()
    {
        Code = string.Empty;
        Name = string.Empty;
        IndexTemplate = string.Empty;
    }

    /// <summary>
    /// Gets the stable code (unique whatever its case).
    /// </summary>
    public string Code { get; private set; }

    /// <summary>
    /// Gets the name (unique whatever its case). The one of a built-in journal is Ukrainian and is translated when shown.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the flow of the documents the journal takes.
    /// </summary>
    public DocumentFlow Flow { get; private set; }

    /// <summary>
    /// Gets the template of the indexes (<see cref="NumberTemplates"/>).
    /// </summary>
    public string IndexTemplate { get; private set; }

    /// <summary>
    /// Gets the place in lists.
    /// </summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Gets a value indicating whether documents are registered in the journal. Its book stays readable when they are not.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the cabinet brought the journal: its code and name stay, and it is never deleted.
    /// </summary>
    public bool IsBuiltIn { get; private set; }

    /// <summary>
    /// Gets a value indicating whether citizens' appeals are registered in it: no list of the journals of documents shows it.
    /// </summary>
    public bool IsForAppeals { get; private set; }

    /// <summary>
    /// Gets the units whose documents the journal takes, with the units under them; none for those of every unit.
    /// </summary>
    public IReadOnlyCollection<RegistrationJournalUnit> Units => _units;

    /// <summary>
    /// Changes the name of an own journal; a built-in one keeps its name.
    /// </summary>
    /// <param name="name">The name.</param>
    public void Rename(string name)
    {
        if (!IsBuiltIn)
        {
            Name = Guard.Text(name, NameMaxLength, "Назва");
        }
    }

    /// <summary>
    /// Sets the place in lists and whether documents are registered in the journal.
    /// </summary>
    /// <param name="sortOrder">The place in lists.</param>
    /// <param name="isActive">Whether it takes documents.</param>
    public void Place(int sortOrder, bool isActive)
    {
        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException(Texts.T("Порядок має бути числом від 0 до {0}.", MaxSortOrder));
        }

        SortOrder = sortOrder;
        IsActive = isActive;
    }

    /// <summary>
    /// Sets how the next indexes read; the documents registered before keep theirs, and the counter goes on.
    /// </summary>
    /// <param name="template">The template (blank: the default one).</param>
    public void Number(string? template) => IndexTemplate = NumberTemplates.CheckOfJournal(template);

    /// <summary>
    /// Limits the journal to the documents of some units and the units under them.
    /// </summary>
    /// <param name="units">The units; none for every unit.</param>
    public void LimitTo(IReadOnlyCollection<Guid> units)
    {
        ArgumentNullException.ThrowIfNull(units);
        var chosen = units.Distinct().ToList();
        if (chosen.Count > MaxUnits)
        {
            throw new DomainException(Texts.T("Журнал може бути обмежений не більше ніж {0} підрозділами.", MaxUnits));
        }

        _units.RemoveAll(u => !chosen.Contains(u.UnitId));
        var added = chosen.Where(id => !_units.Exists(u => u.UnitId == id)).ToList();
        _units.AddRange(added.ConvertAll(id => new RegistrationJournalUnit(Id, id)));
    }

    /// <summary>
    /// Refuses the deletion of a built-in journal.
    /// </summary>
    public void EnsureDeletable()
    {
        if (IsBuiltIn)
        {
            throw new DomainException(Texts.T("Вбудований журнал не можна видалити. Зробіть його неактивним, щоб у ньому не реєстрували документи."));
        }
    }
}
