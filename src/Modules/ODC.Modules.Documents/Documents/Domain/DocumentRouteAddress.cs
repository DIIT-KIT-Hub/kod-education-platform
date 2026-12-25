using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A step of a document's route addressed to a position or a group (<see cref="RouteAddress"/>). The people it leads to
/// get rows of their own (<see cref="DocumentSigner.AddressId"/>) when the route reaches the step; until then the step is
/// waited for by itself, so a route never goes past a position nobody holds.
/// </summary>
public sealed class DocumentRouteAddress : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRouteAddress"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="step">The step with its address.</param>
    internal DocumentRouteAddress(Guid documentId, RouteStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var address = step.Address ?? throw new ArgumentException("The step is addressed to a person.", nameof(step));
        DocumentId = documentId;
        Kind = address.Kind;
        SourceId = address.SourceId;
        RoleId = address.RoleId;
        Name = Guard.Text(address.Name, RouteAddress.NameMaxLength, "Адресат етапу");
        Role = step.Role;
        Stage = step.Stage;
        Order = step.Order;
        DaysLimit = step.DaysLimit;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRouteAddress"/> class for EF Core materialization.
    /// </summary>
    private DocumentRouteAddress()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets whether the step is addressed to a position or a group.
    /// </summary>
    public RouteSourceKind Kind { get; private set; }

    /// <summary>
    /// Gets the unit of the position or the group. No foreign key: a step keeps its name when either is gone.
    /// </summary>
    public Guid SourceId { get; private set; }

    /// <summary>
    /// Gets the role of the position (of the master database's catalog); none for a group.
    /// </summary>
    public Guid? RoleId { get; private set; }

    /// <summary>
    /// Gets what the step is called.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets what the route asks.
    /// </summary>
    public ParticipantRole Role { get; private set; }

    /// <summary>
    /// Gets the 1-based stage.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position on the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets the limit of the stage in calendar days, if it has one.
    /// </summary>
    public int? DaysLimit { get; private set; }

    /// <summary>
    /// Gets when the people of the step were found; <see langword="null"/> while the route has not reached it or nobody
    /// can act on it.
    /// </summary>
    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>
    /// Gets since when the route waits for somebody to fill the step, once the author was told of it.
    /// </summary>
    public DateTimeOffset? UnfilledSince { get; private set; }

    /// <summary>
    /// Gets the address as the author wrote it.
    /// </summary>
    internal RouteAddress Address => new(Kind, SourceId, RoleId, Name);

    /// <summary>
    /// Marks that the people of the step are known.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void Resolve(DateTimeOffset moment)
    {
        ResolvedAt = moment;
        UnfilledSince = null;
    }

    /// <summary>
    /// Marks that nobody can act on the step.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether this is news.</returns>
    internal bool MarkUnfilled(DateTimeOffset moment)
    {
        if (UnfilledSince is not null)
        {
            return false;
        }

        UnfilledSince = moment;
        return true;
    }

    /// <summary>
    /// Forgets who the step led to: they are found anew when the route reaches it again.
    /// </summary>
    internal void Reset()
    {
        ResolvedAt = null;
        UnfilledSince = null;
    }
}
