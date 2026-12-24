namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// How the documents of a manager's organizations move along their routes.
/// </summary>
/// <param name="Days">The period of the finished documents in days, up to now.</param>
/// <param name="InWork">How many documents are on their routes now.</param>
/// <param name="Overdue">How many of them wait for somebody whose deadline has passed.</param>
/// <param name="Finished">How many documents went through their routes within the period.</param>
/// <param name="AverageSeconds">The average time of those from the sending to the completion, in seconds
/// (<see langword="null"/> when there are none).</param>
/// <param name="MedianSeconds">The median of that time, in seconds.</param>
/// <param name="LongestWaiting">The documents that wait the longest, the longest first.</param>
/// <param name="MostOverdue">The people with the most overdue documents, the most first.</param>
public sealed record DocumentsOverviewDto(
    int Days,
    int InWork,
    int Overdue,
    int Finished,
    double? AverageSeconds,
    double? MedianSeconds,
    IReadOnlyList<WaitingDocumentDto> LongestWaiting,
    IReadOnlyList<OverduePersonDto> MostOverdue);
