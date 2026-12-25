namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The appeals counted by one thing.
/// </summary>
/// <param name="Dimension">What they are counted by.</param>
/// <param name="Name">Its name, in the reader's language.</param>
/// <param name="Rows">The rows, the most numerous first.</param>
public sealed record AppealReportSectionDto(AppealReportDimension Dimension, string Name, IReadOnlyList<AppealReportRowDto> Rows);
