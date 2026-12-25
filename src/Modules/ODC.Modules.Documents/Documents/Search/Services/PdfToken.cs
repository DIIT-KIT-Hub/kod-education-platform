namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A token in the content of a page or in a character map.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Text">The name or the operator.</param>
/// <param name="Number">The number.</param>
/// <param name="Bytes">The bytes of the string.</param>
internal readonly record struct PdfToken(PdfTokenKind Kind, string Text = "", double Number = 0, byte[]? Bytes = null);
