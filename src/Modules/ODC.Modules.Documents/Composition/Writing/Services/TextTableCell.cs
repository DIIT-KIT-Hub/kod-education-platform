using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A cell of a table.
/// </summary>
/// <param name="Columns">How many columns it takes.</param>
/// <param name="Content">Its paragraphs.</param>
internal sealed record TextTableCell(int Columns, IReadOnlyList<TextParagraph> Content);
