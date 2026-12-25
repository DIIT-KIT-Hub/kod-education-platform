using ODC.Modules.Documents.Packs.Domain;

namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// A type of a pack beside what the organization has.
/// </summary>
/// <param name="Definition">The type of the pack.</param>
/// <param name="SortOrder">Its place in the lists.</param>
/// <param name="State">What installing does with it.</param>
/// <param name="ExistingId">The type of the organization that stands in its place, if any.</param>
internal sealed record PlannedPackType(DocumentPackType Definition, int SortOrder, DocumentPackItemState State, Guid? ExistingId)
{
    /// <summary>
    /// Gets a value indicating whether installing may create it.
    /// </summary>
    public bool CanCreate => State is DocumentPackItemState.New or DocumentPackItemState.Removed;
}
