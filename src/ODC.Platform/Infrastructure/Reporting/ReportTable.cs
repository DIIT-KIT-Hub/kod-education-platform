namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A list the cabinet writes to a file: a register, a journal, a template of an import. It says what stands in the file and
/// nothing of how it looks: the look is the cabinet's own (<see cref="IReportWriter"/>) and nobody may choose another.
/// </summary>
/// <param name="Title">The title, in the language of the reader.</param>
/// <param name="Columns">The columns.</param>
/// <param name="Rows">The rows, each with a value per column: <see langword="null"/> or the type its
/// <see cref="ReportColumnKind"/> names.</param>
/// <param name="Facts">The filters and the period in words (none: an empty list).</param>
/// <param name="Note">A sentence under the table, or <see langword="null"/>.</param>
/// <param name="IsForImport">Whether the file is filled in and imported again: its workbook then holds the table and the
/// explanations alone, without the moment and the author.</param>
public sealed record ReportTable(
    string Title,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<ReportFact> Facts,
    string? Note = null,
    bool IsForImport = false);
