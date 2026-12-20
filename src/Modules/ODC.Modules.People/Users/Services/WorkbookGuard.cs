using System.IO.Compression;
using ClosedXML.Excel;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// Opens an uploaded XLSX only after its package is checked (a workbook is a ZIP: a few kilobytes can unpack into
/// gigabytes), and bounds what an import then walks: a single cell far away (XFD1048576) would make the used range of a
/// sheet billions of cells.
/// </summary>
internal static class WorkbookGuard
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
    /// Opens an uploaded workbook after checking its package.
    /// </summary>
    /// <param name="content">The workbook (seekable).</param>
    /// <returns>The workbook.</returns>
    /// <exception cref="InvalidDataException">The package unpacks into too much or is not a ZIP.</exception>
    public static XLWorkbook Open(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        CheckPackage(content);
        return new XLWorkbook(content);
    }

    /// <summary>
    /// Checks the package of a workbook: the number of parts, their unpacked size and their compression ratio, as the
    /// central directory declares them (ClosedXML reads a part no further than its declared size); the stream is left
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
    /// The used range of a sheet when it fits an import.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="maxRows">The most rows (the header included).</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <returns>The used range, or null for an empty sheet.</returns>
    /// <exception cref="InvalidDataException">The used range is larger.</exception>
    public static IXLRange? UsedRange(IXLWorksheet sheet, int maxRows, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var used = sheet.RangeUsed();
        if (used is not null && (used.LastRow().RowNumber() > maxRows || used.LastColumn().ColumnNumber() > maxColumns))
        {
            throw new InvalidDataException(Texts.T("Аркуш завеликий: дозволено до {0} рядків і {1} стовпців (перевірте, чи немає даних у далеких клітинках).", maxRows, maxColumns));
        }

        return used;
    }

    /// <summary>
    /// The refusal of a package that unpacks into too much.
    /// </summary>
    /// <returns>The exception.</returns>
    private static InvalidDataException TooLarge() => new(Texts.T("У файлі Excel забагато даних. Розділіть його на кілька файлів."));
}
