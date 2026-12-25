using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// A unit, a position or a group the recipients of a round were chosen by.
/// </summary>
public sealed class AcquaintanceSource : Entity
{
    /// <summary>
    /// The longest name.
    /// </summary>
    public const int NameMaxLength = 400;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceSource"/> class.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="targetId">The unit, or the group.</param>
    /// <param name="roleId">The role of a position.</param>
    /// <param name="withSubUnits">Whether the units inside the unit count too.</param>
    /// <param name="name">Its name at that moment.</param>
    internal AcquaintanceSource(Guid roundId, AcquaintanceSourceKind kind, Guid targetId, Guid? roleId, bool withSubUnits, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        RoundId = roundId;
        Kind = kind;
        TargetId = targetId;
        RoleId = roleId;
        WithSubUnits = withSubUnits;
        Name = name.Length > NameMaxLength ? name[..NameMaxLength] : name;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceSource"/> class for EF Core materialization.
    /// </summary>
    private AcquaintanceSource() => Name = string.Empty;

    /// <summary>
    /// Gets the round.
    /// </summary>
    public Guid RoundId { get; private set; }

    /// <summary>
    /// Gets what the source is.
    /// </summary>
    public AcquaintanceSourceKind Kind { get; private set; }

    /// <summary>
    /// Gets the unit, or the group. No foreign key: either may be deleted later, and then nobody joins it any more.
    /// </summary>
    public Guid TargetId { get; private set; }

    /// <summary>
    /// Gets the role of a position (the catalog of the roles is in the master database).
    /// </summary>
    public Guid? RoleId { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the units inside the unit count too.
    /// </summary>
    public bool WithSubUnits { get; private set; }

    /// <summary>
    /// Gets the name as it was.
    /// </summary>
    public string Name { get; private set; }
}
