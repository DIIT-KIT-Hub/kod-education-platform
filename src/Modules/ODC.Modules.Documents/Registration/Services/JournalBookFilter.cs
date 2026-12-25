namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// The filters of a book.
/// </summary>
/// <param name="From">The first day of registration.</param>
/// <param name="To">The last day of registration (inclusive).</param>
/// <param name="Correspondent">A part of the correspondent's name.</param>
/// <param name="Search">A part of the index, the title, the summary or the correspondent's number.</param>
/// <param name="Descending">Whether the newest line comes first.</param>
internal sealed record JournalBookFilter(DateOnly? From, DateOnly? To, string? Correspondent, string? Search, bool Descending);
