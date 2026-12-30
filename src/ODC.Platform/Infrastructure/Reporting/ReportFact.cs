namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A fact under the title of a file: the period, a filter, an amount.
/// </summary>
/// <param name="Name">What it is, in the language of the reader.</param>
/// <param name="Value">The value as text.</param>
public sealed record ReportFact(string Name, string Value);
