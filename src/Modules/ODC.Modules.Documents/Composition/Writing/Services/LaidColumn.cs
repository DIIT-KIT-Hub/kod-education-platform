namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Lines that stand in a column of their own beside others: the parts of a letterhead, the addressee, a signature.
/// </summary>
/// <param name="Left">How far the column stands from the left margin.</param>
/// <param name="Lines">The lines.</param>
/// <param name="IsAtBottom">Whether its last line stands level with the last line of the highest column.</param>
internal sealed record LaidColumn(double Left, IReadOnlyList<LaidLine> Lines, bool IsAtBottom = false);
