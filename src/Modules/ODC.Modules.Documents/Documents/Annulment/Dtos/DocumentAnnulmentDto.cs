namespace ODC.Modules.Documents.Documents.Annulment.Dtos;

/// <summary>
/// The annulment of a document, as its card tells it: one its parties are deciding on, or one they agreed to. Whoever sees the
/// document is told of it, but only whoever sees the act gets its identifier.
/// </summary>
/// <param name="AnnulledAt">Since when the document is annulled; <see langword="null"/> while the parties are deciding.</param>
/// <param name="ActId">The act, when the user sees it.</param>
/// <param name="ActNumber">The registration number of the act.</param>
/// <param name="Reason">Why the document is annulled; <see langword="null"/> once the act was destroyed.</param>
/// <param name="StartedAt">When the act was sent to the parties.</param>
/// <param name="Agreed">How many parties signed (or approved) the act.</param>
/// <param name="Parties">How many parties there are.</param>
public sealed record DocumentAnnulmentDto(
    DateTimeOffset? AnnulledAt,
    Guid? ActId,
    string? ActNumber,
    string? Reason,
    DateTimeOffset? StartedAt,
    int Agreed,
    int Parties);
