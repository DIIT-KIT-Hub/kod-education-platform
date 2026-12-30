namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A record that stays on one page whole when it fits: a signature, a decision, an employee.
/// </summary>
/// <param name="Title">Who or what.</param>
/// <param name="Facts">What is known.</param>
/// <param name="Tone">The mark.</param>
/// <param name="Status">The word beside the mark.</param>
public sealed record ReportRecord(string Title, IReadOnlyList<ReportFact> Facts, ReportTone Tone = ReportTone.Neutral, string? Status = null) : ReportBlock;
