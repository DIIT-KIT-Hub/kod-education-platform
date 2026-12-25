namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of a route addressed to a position or to a group instead of a person: who that is gets decided when the route
/// reaches the step (<see cref="DocumentPackage.Resolve"/>), and one of them acting is enough.
/// </summary>
/// <param name="Kind">A position or a group, never a person.</param>
/// <param name="SourceId">The unit of the position, or the group.</param>
/// <param name="RoleId">The role of the position; none for a group.</param>
/// <param name="Name">What the step is called on the card, as it was when the route was written.</param>
public sealed record RouteAddress(RouteSourceKind Kind, Guid SourceId, Guid? RoleId, string Name)
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 400;

    /// <summary>
    /// Whether two addresses are the same place: a group or a unit renamed since is still itself.
    /// </summary>
    /// <param name="other">The other address.</param>
    /// <returns><see langword="true"/> when they lead to the same people.</returns>
    public bool Equals(RouteAddress? other)
        => other is not null && Kind == other.Kind && SourceId == other.SourceId && RoleId == other.RoleId;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, SourceId, RoleId);
}
