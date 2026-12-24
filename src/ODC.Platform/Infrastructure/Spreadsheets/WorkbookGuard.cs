using System.IO.Compression;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// Checks the package of an uploaded XLSX before anything reads it: a workbook is a ZIP, and a few kilobytes can unpack
/// into gigabytes. What its sheet may hold is bounded by <see cref="WorkbookReader"/>.
/// </summary>
public static class WorkbookGuard
{
    /// <summary>
    /// The most bytes the parts of a workbook may unpack into.
    /// </summary>
    public const long MaxUnpackedSize = 100L * 1024 * 1024;

    /// <summary>
    /// The most parts of a workbook.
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
    /// Checks the package of a workbook: the number of parts, their unpacked size and their compression ratio, as the
    /// central directory declares them (a part is read no further than its declared size); the stream is left
    /// at its start.
    /// </summary>
    /// <param name="content">The workbook (seekable).</param>
    /// <exception cref="InvalidDataException">The package unpacks into too much or is not a ZIP.</exception>
    public static void CheckPackage(Stream content)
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
            throw new InvalidDataException(Texts.T("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel."), exception);
        }
        finally
        {
            content.Position = start;
        }

        if (parts.Count > MaxParts)
        {
            throw TooLarge();
        }

        long total = 0;
        foreach (var (length, compressed) in parts)
        {
            total += length;
            if (total > MaxUnpackedSize || (length > RatioFloor && length > (long)MaxRatio * Math.Max(1, compressed)))
            {
                throw TooLarge();
            }
        }
    }

    /// <summary>
    /// The refusal of a workbook that holds or unpacks into too much.
    /// </summary>
    /// <returns>The exception.</returns>
    public static InvalidDataException TooLarge() => new(Texts.T("У файлі Excel забагато даних. Розділіть його на кілька файлів."));
}
