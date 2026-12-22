using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ODC.Platform.Shared.Paging;

/// <summary>
/// A place in a list ordered by the moment something was written (and by the identifier among equal moments): the next
/// part begins after it, whatever was added to or removed from the list meanwhile. A client gets it as an opaque text.
/// </summary>
/// <param name="Moment">The moment of the last entry read.</param>
/// <param name="Id">Its identifier.</param>
public sealed record MomentCursor(DateTimeOffset Moment, Guid Id)
{
    /// <summary>
    /// The length of the identifier in the text.
    /// </summary>
    private const int IdLength = 32;

    /// <summary>
    /// Reads a cursor a client sent back.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="cursor">The cursor.</param>
    /// <returns>Whether the text is a cursor.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out MomentCursor? cursor)
    {
        cursor = null;
        if (text is null || text.Length <= IdLength + 1 || text[^(IdLength + 1)] != '-')
        {
            return false;
        }

        if (!long.TryParse(text.AsSpan(0, text.Length - IdLength - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(text.AsSpan(text.Length - IdLength), "N", out var id))
        {
            return false;
        }

        cursor = new MomentCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    /// <summary>
    /// The text a client sends back to go on from here.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Moment.UtcTicks}-{Id:N}");
}
