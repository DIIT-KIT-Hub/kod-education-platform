using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Domain;

/// <summary>
/// A person of a saved route. The identifier is deliberately no foreign key: a person of another organization may have no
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
    /// Gets the identifier of the person's account (no foreign key, see the class).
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
}
