namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// The people a choice comes to.
/// </summary>
/// <param name="People">Whom to ask.</param>
/// <param name="Acknowledged">How many are left out because they have acknowledged this very file before.</param>
/// <param name="WithoutAccess">How many are left out because they may not open documents at all.</param>
internal sealed record ExpandedRecipients(IReadOnlyList<Guid> People, int Acknowledged, int WithoutAccess);
