namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Names with their values, one under another in two columns.
/// </summary>
/// <param name="Items">The facts.</param>
public sealed record ReportFacts(IReadOnlyList<ReportFact> Items) : ReportBlock;
