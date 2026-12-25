namespace ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

/// <summary>
/// A journal of incoming documents.
/// </summary>
/// <param name="Id">The journal.</param>
/// <param name="Name">The name (of a built-in one translated).</param>
/// <param name="UnitIds">The units of the list whose documents it takes.</param>
public sealed record IncomingJournalDto(Guid Id, string Name, IReadOnlyList<Guid> UnitIds);
