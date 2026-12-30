using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Reads back the files the cabinet makes: the tests judge what a person finds in them, not the call that made them.
/// </summary>
internal static class SavedFiles
{
    /// <summary>
    /// Reads the bytes of a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The bytes.</returns>
    public static async Task<byte[]> BytesAsync(DownloadableFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        await using var content = file.Content;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, TestContext.Current.CancellationToken);
        return buffer.ToArray();
    }

    /// <summary>
    /// Reads a CSV file as text.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The text.</returns>
    public static async Task<string> TextAsync(DownloadableFile file)
        => Encoding.UTF8.GetString(await BytesAsync(file));

    /// <summary>
    /// Opens a workbook.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The workbook: the table on its first sheet, what is known about the file on the second.</returns>
    public static async Task<XLWorkbook> WorkbookAsync(DownloadableFile file)
        => new(new MemoryStream(await BytesAsync(file)));

    /// <summary>
    /// The cell of a row under a heading.
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="title">The heading of the column.</param>
    /// <param name="row">The row, from 2 on: the first one holds the headings.</param>
    /// <returns>The cell.</returns>
    public static IXLCell CellOf(XLWorkbook workbook, string title, int row = 2)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        var sheet = workbook.Worksheet(1);
        return sheet.Cell(row, Assert.Single(sheet.Row(1).CellsUsed(), c => c.GetString() == title).Address.ColumnNumber);
    }

    /// <summary>
    /// What the second sheet of a workbook tells about it.
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns>The facts by their names.</returns>
    public static Dictionary<string, string> FactsOf(XLWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        return workbook.Worksheet(2).RowsUsed()
            .Where(static r => !r.Cell(1).IsEmpty())
            .ToDictionary(static r => r.Cell(1).GetString(), static r => r.Cell(2).GetString(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Reads the text of a PDF the way the search of the cabinet does, without any white space: a long value goes over to
    /// the next line wherever it has to.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The text to give to <see cref="Holds"/>.</returns>
    public static async Task<string> PdfTextAsync(DownloadableFile file)
    {
        var bytes = await BytesAsync(file);
        Assert.Equal("%PDF-"u8.ToArray(), bytes[..5]);
        using var extraction = new TextExtraction(PdfLimits.Default, int.MaxValue / 8, NullLogger<TextExtraction>.Instance);
        var read = await extraction.ExtractAsync("sheet.pdf", _ => Task.FromResult<Stream>(new MemoryStream(bytes)), TestContext.Current.CancellationToken);
        return Squeeze(read.Text ?? string.Empty);
    }

    /// <summary>
    /// Whether the text of a PDF holds a phrase.
    /// </summary>
    /// <param name="text">The text without white space.</param>
    /// <param name="phrase">The phrase as a person reads it.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Holds(string text, string phrase)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains(Squeeze(phrase), StringComparison.Ordinal);
    }

    /// <summary>
    /// A text without white space.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>What is left.</returns>
    private static string Squeeze(string text)
        => string.Concat(text.Where(static c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format));
}
