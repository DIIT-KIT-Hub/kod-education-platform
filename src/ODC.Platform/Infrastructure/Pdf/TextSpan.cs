namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// A piece of text of one style.
/// </summary>
/// <param name="Text">The text; a line feed begins a new line of the same paragraph.</param>
/// <param name="Style">The style.</param>
public sealed record TextSpan(string Text, TextStyle Style);
