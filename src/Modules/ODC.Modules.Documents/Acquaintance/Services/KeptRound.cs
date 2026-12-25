using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// A round the current user keeps, with its document.
/// </summary>
/// <param name="Document">The document (not tracked).</param>
/// <param name="Round">The round with its sources (tracked).</param>
internal sealed record KeptRound(Document Document, AcquaintanceRound Round);
