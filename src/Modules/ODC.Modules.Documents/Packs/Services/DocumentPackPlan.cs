using ODC.Modules.Documents.Packs.Domain;

namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// What installing a pack would do in this organization now.
/// </summary>
/// <param name="Pack">The pack.</param>
/// <param name="Types">Its types.</param>
/// <param name="Route">Its base route.</param>
/// <param name="ExistingTypes">How many types of documents the organization has already.</param>
internal sealed record DocumentPackPlan(DocumentPack Pack, IReadOnlyList<PlannedPackType> Types, PlannedPackRoute Route, int ExistingTypes);
