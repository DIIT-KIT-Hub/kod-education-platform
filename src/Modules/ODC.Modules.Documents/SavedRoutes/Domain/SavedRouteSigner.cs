using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Domain;

/// <summary>
/// A place of a saved route: a person, a position or a group. A position or a group stays one (the people are found by the
/// document whose route reaches it). The identifier of a person is deliberately no foreign key: a person of another organization may have no
/// profile copy here yet, and saving a route admits nobody — only a document that puts them on its own route does.
/// </summary>
public sealed class SavedRouteSigner : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SavedRouteSigner"/> class.
    /// </summary>
    /// <param name="routeId">The saved route.</param>
    /// <param name="step">The person, their role and their place on the route.</param>
    internal SavedRouteSigner(Guid routeId, RouteStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        RouteId = routeId;
        UserId = step.UserId;
        Role = step.Role;
        Stage = step.Stage;
        Order = step.Order;
        DaysLimit = step.DaysLimit;
        SourceKind = step.Address?.Kind ?? RouteSourceKind.Person;
        SourceId = step.Address?.SourceId;
        RoleId = step.Address?.RoleId;
        SourceName = step.Address?.Name;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SavedRouteSigner"/> class for EF Core materialization.
    /// </summary>
    private SavedRouteSigner()
    {
    }

    /// <summary>
    /// Gets the identifier of the saved route.
    /// </summary>
    public Guid RouteId { get; private set; }

    /// <summary>
    /// Gets the identifier of the person's account (no foreign key, see the class); empty for a position and a group.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets what the route asks of the person.
    /// </summary>
    public ParticipantRole Role { get; private set; }

    /// <summary>
    /// Gets the 1-based stage.
    /// </summary>
    public int Stage { get; private set; }

    /// <summary>
    /// Gets the 1-based position in the route.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// Gets how many calendar days the stage gives its participants, if it has a deadline (the rows of one stage hold the
    /// same number).
    /// </summary>
    public int? DaysLimit { get; private set; }

    /// <summary>
    /// Gets whether the place is addressed to a person, a position or a group.
    /// </summary>
    public RouteSourceKind SourceKind { get; private set; }

    /// <summary>
    /// Gets the unit of the position, or the group.
    /// </summary>
    public Guid? SourceId { get; private set; }

    /// <summary>
    /// Gets the role of the position.
    /// </summary>
    public Guid? RoleId { get; private set; }

    /// <summary>
    /// Gets what the position or the group was called when the route was saved.
    /// </summary>
    public string? SourceName { get; private set; }

    /// <summary>
    /// Gets the position or the group, or <see langword="null"/> for a person.
    /// </summary>
    internal RouteAddress? Address => SourceId is { } source ? new RouteAddress(SourceKind, source, RoleId, SourceName ?? string.Empty) : null;

    /// <summary>
    /// Gets the place as a route has it.
    /// </summary>
    internal RouteParticipant Place => new(UserId, Role, Address);
}
