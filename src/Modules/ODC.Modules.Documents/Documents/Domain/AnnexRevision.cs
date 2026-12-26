namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// The revision of an annex somebody was shown.
/// </summary>
/// <param name="Id">The annex.</param>
/// <param name="Revision">Its revision (<see cref="Document.Revision"/>).</param>
public readonly record struct AnnexRevision(Guid Id, int Revision);
