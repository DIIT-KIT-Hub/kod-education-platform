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
    /// <param name="userId">The person.</param>
    /// <param name="order">The 1-based position in the route.</param>
    internal SavedRouteSigner(Guid routeId, Guid userId, int order)
    {
        RouteId = routeId;
        UserId = userId;
        Order = order;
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
    /// Gets the 1-based position in the route.
    /// </summary>
    public int Order { get; private set; }
}
