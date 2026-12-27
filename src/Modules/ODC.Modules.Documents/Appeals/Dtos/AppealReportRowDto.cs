namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// A row of the report: the received ones are the sum of those in time, late, pending and not considered.
/// </summary>
/// <param name="Name">What is counted, in the reader's language.</param>
/// <param name="Received">How many were registered.</param>
/// <param name="InTime">How many were answered, sent on or returned in time.</param>
/// <param name="Late">How many were answered, sent on or returned late.</param>
/// <param name="Pending">How many still wait.</param>
/// <param name="Overdue">How many of those that wait are past their deadline.</param>
/// <param name="NotConsidered">How many are not considered.</param>
public sealed record AppealReportRowDto(string Name, int Received, int InTime, int Late, int Pending, int Overdue, int NotConsidered);
