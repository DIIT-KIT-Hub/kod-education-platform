namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// How a piece of text is written.
/// </summary>
[Flags]
public enum TextStyle
{
    /// <summary>
    /// Plainly.
    /// </summary>
    None = 0,

    /// <summary>
    /// In bold.
    /// </summary>
    Bold = 1,

    /// <summary>
    /// In italic.
    /// </summary>
    Italic = 2,

    /// <summary>
    /// Underlined.
    /// </summary>
    Underline = 4,
}
