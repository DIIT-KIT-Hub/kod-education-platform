using System.Globalization;
using ODC.Processing.Core.Images;

namespace ODC.Processing.Core.Protocol;

/// <summary>
/// Writes and reads what a request says of its image.
/// </summary>
public static class ImageRequest
{
    /// <summary>
    /// The longest fraction of an area: a digit, a point and ten digits.
    /// </summary>
    private const int MaxFractionLength = 12;

    /// <summary>
    /// How far a sum of two fractions may pass 1 by its rounding.
    /// </summary>
    private const double Tolerance = 0.001;

    /// <summary>
    /// The name of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string NameOf(ImageKind kind) => kind switch
    {
        ImageKind.Avatar => "avatar",
        ImageKind.News => "news",
        ImageKind.Chat => "chat",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of image."),
    };

    /// <summary>
    /// Finds a kind by its exact name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The kind, or <see langword="null"/> for any other text.</returns>
    public static ImageKind? KindOf(string? name) => name switch
    {
        "avatar" => ImageKind.Avatar,
        "news" => ImageKind.News,
        "chat" => ImageKind.Chat,
        _ => null,
    };

    /// <summary>
    /// Writes an area: left, top, width and height with ten decimals, separated by commas (a negative zero loses its sign).
    /// </summary>
    /// <param name="area">The area.</param>
    /// <returns>The text.</returns>
    public static string Format(ImageArea area)
        => string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(area.Left):F10},{Math.Abs(area.Top):F10},{area.Width:F10},{area.Height:F10}");

    /// <summary>
    /// Reads an area.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="area">The area read.</param>
    /// <returns>Whether the text is four plain fractions that lie inside the image.</returns>
    public static bool TryParse(string text, out ImageArea area)
    {
        ArgumentNullException.ThrowIfNull(text);
        area = default;
        var parts = text.Split(',');
        Span<double> values = stackalloc double[4];
        if (parts.Length != values.Length)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            // A sign, an exponent, white space or a name such as NaN is refused.
            if (parts[i].Length > MaxFractionLength || !double.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i]) || values[i] > 1 + Tolerance)
            {
                return false;
            }
        }

        area = new ImageArea(values[0], values[1], values[2], values[3]);
        return area.Width > 0 && area.Height > 0 && area.Left + area.Width <= 1 + Tolerance && area.Top + area.Height <= 1 + Tolerance;
    }
}
