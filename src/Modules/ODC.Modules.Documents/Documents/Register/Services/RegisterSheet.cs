using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Documents.Register.Services;

/// <summary>
/// Writes a table of texts as a file a spreadsheet program opens: XLSX (Office Open XML with inline texts, so no cell is
/// ever a formula or a number) or CSV (UTF-8 with a byte order mark, «;», every field in quotes, formulas neutralized).
/// </summary>
internal static partial class RegisterSheet
{
    /// <summary>
    /// The longest text of an XLSX cell (the limit of Excel).
    /// </summary>
    public const int MaxCellLength = 32_767;

    /// <summary>
    /// The width of the columns of a workbook, in characters.
    /// </summary>
    private const int ColumnWidth = 24;

    /// <summary>
    /// The namespace of the workbook's parts.
    /// </summary>
    private const string SheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The namespace of the relationships a part names.
    /// </summary>
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The parts of a workbook that are the same in every file: their names and contents.
    /// </summary>
    private static readonly (string Name, string Content)[] FixedParts =
    [
        ("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>"""),
        ("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
        ("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>"""),
        ("xl/styles.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF000000"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="49" fontId="1" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>"""),
    ];

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="name">The name of the sheet (XLSX).</param>
    /// <param name="headers">The headers of the columns.</param>
    /// <param name="rows">The rows, each with a value per column.</param>
    /// <returns>The content.</returns>
    public static byte[] Write(RegisterFormat format, string name, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        return format == RegisterFormat.Csv ? WriteCsv(headers, rows) : WriteWorkbook(name, headers, rows);
    }

    /// <summary>
    /// Prevents formula injection in a CSV file, as the export of users does (audit WEB-05): an apostrophe goes before every
    /// sign a spreadsheet would take for the beginning of a formula, at the start of the value and after anything inside it
    /// that some program separates fields by.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The safe value.</returns>
    internal static string Neutralize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = FormulaStartPattern().Replace(value, "$0'");
        return safe[0] is '\t' or '\r' or '\n' ? "'" + safe : safe;
    }

    /// <summary>
    /// Writes the CSV file.
    /// </summary>
    /// <param name="headers">The headers.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>The content.</returns>
    private static byte[] WriteCsv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        var text = new StringBuilder();
        AppendRecord(text, headers);
        foreach (var row in rows)
        {
            AppendRecord(text, row);
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    /// <summary>
    /// Adds one line of a CSV file.
    /// </summary>
    /// <param name="text">The file so far.</param>
    /// <param name="cells">The values.</param>
    private static void AppendRecord(StringBuilder text, IReadOnlyList<string?> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                text.Append(';');
            }

            text.Append('"').Append(Neutralize(cells[i]).Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
        }

        text.Append("\r\n");
    }

    /// <summary>
    /// Writes the workbook: one sheet whose header row is frozen and filters the columns.
    /// </summary>
    /// <param name="name">The name of the sheet.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>The content.</returns>
    private static byte[] WriteWorkbook(string name, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var part in FixedParts)
            {
                using var content = archive.CreateEntry(part.Name).Open();
                content.Write(Encoding.UTF8.GetBytes(part.Content));
            }

            using (var content = archive.CreateEntry("xl/workbook.xml").Open())
            {
                WriteWorkbookPart(content, name);
            }

            using (var content = archive.CreateEntry("xl/worksheets/sheet1.xml").Open())
            {
                WriteSheetPart(content, headers, rows);
            }
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Writes the part that names the sheet.
    /// </summary>
    /// <param name="content">The part.</param>
    /// <param name="name">The name of the sheet.</param>
    private static void WriteWorkbookPart(Stream content, string name)
    {
        using var xml = XmlWriter.Create(content);
        xml.WriteStartDocument(standalone: true);
        xml.WriteStartElement("workbook", SheetNamespace);
        xml.WriteStartElement("sheets", SheetNamespace);
        xml.WriteStartElement("sheet", SheetNamespace);
        xml.WriteAttributeString("name", name);
        xml.WriteAttributeString("sheetId", "1");
        xml.WriteAttributeString("r", "id", RelationshipNamespace, "rId1");
        xml.WriteEndDocument();
    }

    /// <summary>
    /// Writes the part with the cells.
    /// </summary>
    /// <param name="content">The part.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="rows">The rows.</param>
    private static void WriteSheetPart(Stream content, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var xml = XmlWriter.Create(content);
        xml.WriteStartDocument(standalone: true);
        xml.WriteStartElement("worksheet", SheetNamespace);

        xml.WriteStartElement("sheetViews", SheetNamespace);
        xml.WriteStartElement("sheetView", SheetNamespace);
        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane", SheetNamespace);
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("activePane", "bottomLeft");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();

        xml.WriteStartElement("cols", SheetNamespace);
        xml.WriteStartElement("col", SheetNamespace);
        xml.WriteAttributeString("min", "1");
        xml.WriteAttributeString("max", XmlConvert.ToString(headers.Count));
        xml.WriteAttributeString("width", XmlConvert.ToString(ColumnWidth));
        xml.WriteAttributeString("customWidth", "1");
        xml.WriteEndElement();
        xml.WriteEndElement();

        xml.WriteStartElement("sheetData", SheetNamespace);
        WriteRow(xml, headers, style: 1);
        var count = 1;
        foreach (var row in rows)
        {
            WriteRow(xml, row, style: 0);
            count++;
        }

        xml.WriteEndElement();

        xml.WriteStartElement("autoFilter", SheetNamespace);
        xml.WriteAttributeString("ref", $"A1:{(char)('A' + headers.Count - 1)}{XmlConvert.ToString(count)}");
        xml.WriteEndDocument();
    }

    /// <summary>
    /// Writes one row of texts (its cells follow one another, so none names its place).
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <param name="cells">The values.</param>
    /// <param name="style">The style of the cells.</param>
    private static void WriteRow(XmlWriter xml, IReadOnlyList<string?> cells, int style)
    {
        xml.WriteStartElement("row", SheetNamespace);
        foreach (var cell in cells)
        {
            xml.WriteStartElement("c", SheetNamespace);
            xml.WriteAttributeString("s", XmlConvert.ToString(style));
            xml.WriteAttributeString("t", "inlineStr");
            xml.WriteStartElement("is", SheetNamespace);
            xml.WriteStartElement("t", SheetNamespace);
            xml.WriteAttributeString("xml", "space", null, "preserve");
            xml.WriteString(Printable(cell));
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    /// <summary>
    /// A value without the characters XML cannot hold (control characters, halves of surrogate pairs), cut to the longest
    /// text of a cell.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string Printable(string? value)
    {
        var text = new StringBuilder();
        foreach (var rune in (value ?? string.Empty).EnumerateRunes())
        {
            if (text.Length + rune.Utf16SequenceLength > MaxCellLength)
            {
                break;
            }

            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
            {
                text.Append(rune.ToString());
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Matches the place right before a sign that begins a formula (= + - @ and their full-width forms) at the start of a
    /// value or after a separator (comma, semicolon, vertical bar, tab, line break), white space and quotes in between.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("(^|[,;|\\t\\r\\n])[\\s\"]*(?=[=+\\-@\\uFF1D\\uFF0B\\uFF0D\\uFF20])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FormulaStartPattern();
}
