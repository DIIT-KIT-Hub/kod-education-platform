namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A paragraph, a heading or an item of a list.
/// </summary>
/// <param name="Spans">The text.</param>
/// <param name="Alignment">Where its lines stand.</param>
/// <param name="Heading">The level of a heading, from 1 to 3; 0 for a paragraph.</param>
/// <param name="Indent">In how many lists it is.</param>
/// <param name="Marker">The mark before an item of a list.</param>
internal sealed record TextParagraph(IReadOnlyList<TextSpan> Spans, TextAlignment Alignment, int Heading, int Indent, string? Marker) : TextBlock;
