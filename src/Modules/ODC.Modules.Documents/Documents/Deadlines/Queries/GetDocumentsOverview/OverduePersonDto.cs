using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// A person whom documents wait for past their deadlines.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Position">Their primary position, if they hold one here.</param>
/// <param name="Count">How many documents of the manager's organizations wait for them past the deadline.</param>
/// <param name="EarliestDueAt">The earliest of those deadlines.</param>
public sealed record OverduePersonDto(UserRefDto Person, string? Position, int Count, DateTimeOffset EarliestDueAt);
