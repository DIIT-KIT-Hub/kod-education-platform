using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// A workbook of one sheet written part by part, as no spreadsheet program would write it.
/// </summary>
internal static class RawWorkbook
{
    /// <summary>
    /// Writes a workbook.
    /// </summary>
    /// <param name="content">The content of the sheet.</param>
    /// <param name="shared">The only text the cells share, if any.</param>
    /// <param name="sharedTexts">How many shared texts to write instead: each its own number in hexadecimal.</param>
    /// <param name="state">The state of the sheet (<c>hidden</c>, <c>veryHidden</c>), if any.</param>
    /// <returns>The file.</returns>
    public static byte[] Of(string content, string? shared = null, int sharedTexts = 0, string? state = null)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string type = "application/vnd.openxmlformats-officedocument.spreadsheetml";
        const string package = "http://schemas.openxmlformats.org/package/2006";
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part("[Content_Types].xml", $"<Types xmlns=\"{package}/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{type}.sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{type}.worksheet+xml\"/><Override PartName=\"/xl/strings.xml\" ContentType=\"{type}.sharedStrings+xml\"/></Types>");
            Part("_rels/.rels", $"<Relationships xmlns=\"{package}/relationships\"><Relationship Id=\"r1\" Type=\"{relations}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{package}/relationships\"><Relationship Id=\"r1\" Type=\"{relations}/worksheet\" Target=\"sheet1.xml\"/><Relationship Id=\"r2\" Type=\"{relations}/sharedStrings\" Target=\"strings.xml\"/></Relationships>");
            Part("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{relations}\"><sheets><sheet name=\"S\" sheetId=\"1\"{(state is null ? string.Empty : $" state=\"{state}\"")} r:id=\"r1\"/></sheets></workbook>");
            Part("xl/sheet1.xml", $"<worksheet xmlns=\"{main}\">{content}</worksheet>");
            if (sharedTexts == 0)
            {
                Part("xl/strings.xml", $"<sst xmlns=\"{main}\">{(shared is null ? string.Empty : $"<si><t xml:space=\"preserve\">{shared}</t></si>")}</sst>");
            }
            else
            {
                using var table = zip.CreateEntry("xl/strings.xml").Open();
                table.Write(Encoding.UTF8.GetBytes($"<sst xmlns=\"{main}\">"));
                for (var number = 0; number < sharedTexts; number++)
                {
                    table.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<si><t>{number:x}</t></si>")));
                }

                table.Write("</sst>"u8);
            }

            void Part(string name, string xml)
            {
                using var part = zip.CreateEntry(name).Open();
                part.Write(Encoding.UTF8.GetBytes(xml));
            }
        }

        return file.ToArray();
    }

    /// <summary>
    /// A row of texts.
    /// </summary>
    /// <param name="number">The number of the row.</param>
    /// <param name="texts">The texts from the first column on.</param>
    /// <returns>The XML.</returns>
    public static string Row(int number, params string[] texts) => RowWith(number, string.Empty, texts);

    /// <summary>
    /// A row of texts with attributes of its own.
    /// </summary>
    /// <param name="number">The number of the row.</param>
    /// <param name="attributes">The attributes.</param>
    /// <param name="texts">The texts from the first column on.</param>
    /// <returns>The XML.</returns>
    public static string RowWith(int number, string attributes, params string[] texts)
        => $"<row r=\"{number}\" {attributes}>{string.Concat(texts.Select(static text => $"<c t=\"inlineStr\"><is><t>{text}</t></is></c>"))}</row>";
}
