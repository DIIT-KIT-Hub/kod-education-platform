using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A table with columns of one width.
/// </summary>
/// <param name="Columns">How many columns it has.</param>
/// <param name="Rows">The cells by rows.</param>
internal sealed record TextTable(int Columns, IReadOnlyList<IReadOnlyList<TextTableCell>> Rows) : TextBlock;
