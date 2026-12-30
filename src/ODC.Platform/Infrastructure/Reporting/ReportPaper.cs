namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A sheet the cabinet prints about one thing: the sheet of signatures, the protocol of a verification, the sheet of an
/// acquaintance. Like <see cref="ReportTable"/> it says nothing of its look.
/// </summary>
/// <param name="Title">What the sheet is.</param>
/// <param name="Subject">What it is about: the title of the document.</param>
/// <param name="Blocks">The parts, from the top to the bottom.</param>
/// <param name="Mark">A word across the head of a sheet that is no longer in force («Анульовано»), or <see langword="null"/>.</param>
public sealed record ReportPaper(string Title, string? Subject, IReadOnlyList<ReportBlock> Blocks, string? Mark = null);
