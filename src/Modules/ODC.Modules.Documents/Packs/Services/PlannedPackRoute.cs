using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Packs.Domain;

namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// The base route of a pack beside what the organization has.
/// </summary>
/// <param name="Definition">The route of the pack.</param>
/// <param name="State">What installing does with it.</param>
/// <param name="ExistingId">The route this pack created before, while it is still there.</param>
/// <param name="Stages">Its stages addressed to the positions of this organization, when it can be created.</param>
internal sealed record PlannedPackRoute(DocumentPackRoute Definition, DocumentPackItemState State, Guid? ExistingId, IReadOnlyList<RouteStage> Stages)
{
    /// <summary>
    /// Gets a value indicating whether installing may create it.
    /// </summary>
    public bool CanCreate => State is DocumentPackItemState.New or DocumentPackItemState.Removed;
}
