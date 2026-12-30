using System.IO.Compression;

namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// Checks the package of an uploaded workbook or another office document before anything reads it: it is a ZIP, and a few
/// kilobytes can unpack into gigabytes. What the sheet of an imported table may hold is bounded by <see cref="WorkbookReader"/>.
/// </summary>
public static class WorkbookGuard
{
    /// <summary>
    /// The most bytes the parts of a document may unpack into.
    /// </summary>
    public const long MaxUnpackedSize = 100L * 1024 * 1024;

    /// <summary>
    /// The most bytes the parts of an imported table may unpack into: the largest one has 5 MB and holds texts alone.
    /// </summary>
    public const long MaxTableSize = 32L * 1024 * 1024;

    /// <summary>
    /// The most parts of a package.
    /// </summary>
    public const int MaxParts = 2_000;

    /// <summary>
    /// The highest compression ratio of a part larger than <see cref="RatioFloor"/>.
    /// </summary>
    public const int MaxRatio = 200;

    /// <summary>
    /// Parts up to this size may compress as well as they like.
    /// </summary>
    private const long RatioFloor = 1024 * 1024;

    /// <summary>
    /// Checks a package: the number of parts, their unpacked size and their compression ratio, as the central directory
    /// declares them (a part is read no further than its declared size); the stream is left at its start.
    /// </summary>
    /// <param name="content">The package (seekable).</param>
    /// <param name="maxUnpackedSize">The most bytes its parts may unpack into.</param>
    /// <returns>Whether it may be opened, or why not.</returns>
    public static PackageVerdict Check(Stream content, long maxUnpackedSize)
    {
        ArgumentNullException.ThrowIfNull(content);
        var start = content.Position;
        List<(long Length, long Compressed)> parts;
        try
        {
            using var package = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            parts = [.. package.Entries.Select(static part => (part.Length, part.CompressedLength))];
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            return PackageVerdict.Unreadable;
        }
        finally
        {
            content.Position = start;
        }

        if (parts.Count > MaxParts)
        {
            return PackageVerdict.TooLarge;
        }

        long total = 0;
        foreach (var (length, compressed) in parts)
        {
            total += length;
            if (total > maxUnpackedSize || (length > RatioFloor && length > (long)MaxRatio * Math.Max(1, compressed)))
            {
                return PackageVerdict.TooLarge;
            }
        }

        return PackageVerdict.Sound;
    }
}
