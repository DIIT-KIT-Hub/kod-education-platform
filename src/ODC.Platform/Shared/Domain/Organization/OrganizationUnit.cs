using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Organization;

/// <summary>
/// A node of the organizational structure: an organization or one of its units (department, division, sector, branch…).
/// Top-level nodes are organizations; their kind comes from the administrator-defined <see cref="UnitType"/> catalog.
/// </summary>
public sealed class OrganizationUnit : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 256;

    /// <summary>
    /// Maximum length of <see cref="ShortName"/>.
    /// </summary>
    public const int ShortNameMaxLength = 64;

    /// <summary>
    /// Maximum length of <see cref="Code"/>.
    /// </summary>
    public const int CodeMaxLength = 32;

    /// <summary>
    /// The child units.
    /// </summary>
    private readonly List<OrganizationUnit> _children = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationUnit"/> class.
    /// </summary>
    /// <param name="code">Unique short code used for imports (e.g. <c>HR</c>).</param>
    /// <param name="name">Full official name.</param>
    /// <param name="typeId">The unit type identifier.</param>
    /// <param name="parentId">The parent unit identifier, <see langword="null"/> for a top-level organization.</param>
    public OrganizationUnit(string code, string name, Guid typeId, Guid? parentId)
    {
        Code = Guard.Code(code, CodeMaxLength);
        Name = Guard.Text(name, NameMaxLength, "Назва");
        TypeId = typeId;
        ParentId = parentId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationUnit"/> class for EF Core materialization.
    /// </summary>
    private OrganizationUnit()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the unique short code of the unit (upper-case latin letters, digits, dashes).
    /// </summary>
    public string Code { get; private set; }

    /// <summary>
    /// Gets the full official name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the abbreviation (e.g. «ВК»).
    /// </summary>
    public string? ShortName { get; private set; }

    /// <summary>
    /// Gets the code of the organization in the state register (ЄДРПОУ), or <see langword="null"/> while nobody entered it
    /// or the unit is no organization: the electronic seal put on its documents must be one of this code.
    /// </summary>
    public string? Edrpou { get; private set; }

    /// <summary>
    /// Gets the unit type identifier (a type of the master database's catalog).
    /// </summary>
    public Guid TypeId { get; private set; }

    /// <summary>
    /// Gets the parent unit identifier.
    /// </summary>
    public Guid? ParentId { get; private set; }

    /// <summary>
    /// Gets the parent unit.
    /// </summary>
    public OrganizationUnit? Parent { get; private set; }

    /// <summary>
    /// Gets the direct child units.
    /// </summary>
    public IReadOnlyCollection<OrganizationUnit> Children => _children;

    /// <summary>
    /// Gets the display order among siblings.
    /// </summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the unit is active (inactive units are kept for history).
    /// </summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// Creates the root unit of an organization's database: it has the identifier of the organization in the registry.
    /// </summary>
    /// <param name="id">The organization's identifier.</param>
    /// <param name="code">Unique short code.</param>
    /// <param name="name">Full official name.</param>
    /// <param name="typeId">The unit type identifier (an organization type).</param>
    /// <returns>The root unit.</returns>
    public static OrganizationUnit Root(Guid id, string code, string name, Guid typeId) => new(code, name, typeId, null) { Id = id };

    /// <summary>
    /// Updates the descriptive data of the unit.
    /// </summary>
    /// <param name="code">The new unique code.</param>
    /// <param name="name">The new full name.</param>
    /// <param name="shortName">The new abbreviation.</param>
    /// <param name="typeId">The new unit type identifier.</param>
    /// <param name="sortOrder">The display order among siblings.</param>
    public void Update(string code, string name, string? shortName, Guid typeId, int sortOrder)
    {
        // Every value is checked before any is changed: a refused update leaves the unit as it was.
        var newCode = Guard.Code(code, CodeMaxLength);
        var newName = Guard.Text(name, NameMaxLength, "Назва");
        var newShortName = Guard.OptionalText(shortName, ShortNameMaxLength, "Скорочена назва");
        (Code, Name, ShortName) = (newCode, newName, newShortName);
        TypeId = typeId;
        SortOrder = sortOrder;
    }

    /// <summary>
    /// Sets the code of the organization in the state register.
    /// </summary>
    /// <param name="edrpou">The typed code; blank for none.</param>
    /// <exception cref="DomainException">It is no code.</exception>
    public void SetEdrpou(string? edrpou) => Edrpou = string.IsNullOrWhiteSpace(edrpou) ? null : EdrpouCode.Read(edrpou);

    /// <summary>
    /// Moves the unit under another parent.
    /// </summary>
    /// <param name="parentId">The new parent identifier.</param>
    /// <param name="descendantIds">Identifiers of all current descendants, used to prevent cycles.</param>
    public void MoveTo(Guid? parentId, IReadOnlySet<Guid> descendantIds)
    {
        ArgumentNullException.ThrowIfNull(descendantIds);

        if (parentId == Id || (parentId is { } id && descendantIds.Contains(id)))
        {
            throw new DomainException(Texts.T("Підрозділ не може бути вкладений сам у себе."));
        }

        ParentId = parentId;
    }

    /// <summary>
    /// Activates or deactivates the unit.
    /// </summary>
    /// <param name="isActive">The new state.</param>
    public void SetActive(bool isActive) => IsActive = isActive;
}
