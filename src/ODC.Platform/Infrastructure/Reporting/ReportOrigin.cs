namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Where a file comes from: written on every page of a PDF and on the second sheet of a workbook.
/// </summary>
/// <param name="Organization">The organization, or <see langword="null"/> for a file of the whole cabinet.</param>
/// <param name="Person">Who asked for the file, or <see langword="null"/> when nobody did.</param>
/// <param name="Moment">When it was made.</param>
internal sealed record ReportOrigin(string? Organization, string? Person, DateTimeOffset Moment);
