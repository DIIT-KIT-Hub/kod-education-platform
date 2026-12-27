namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The piece of the text around a value, by which a person checks it.
/// </summary>
internal static class Snippets
{
    /// <summary>
    /// The longest snippet.
    /// </summary>
    public const int MaxLength = 200;

    /// <summary>
    /// Cuts the line around a value.
    /// </summary>
    /// <param name="finding">The value.</param>
    /// <param name="showsPeople">Whether the reader is shown whole taxpayer numbers.</param>
    /// <returns>Plain text of at most <see cref="MaxLength"/> characters.</returns>
    public static string Of(Finding finding, bool showsPeople)
    {
        ArgumentNullException.ThrowIfNull(finding);

        // Hidden before it is cut: a cut through a number would leave digits nothing recognizes any more.
        var line = showsPeople ? finding.Line.Text : PersonalCodes.Hide(finding.Line.Text);
        var start = 0;
        if (line.Length > MaxLength)
        {
            var spare = Math.Max(0, MaxLength - finding.Length) / 2;
            start = Math.Clamp(finding.Start - spare, 0, line.Length - MaxLength);
        }

        var piece = line.Substring(start, Math.Min(MaxLength, line.Length - start));
        return string.Join(' ', piece.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
