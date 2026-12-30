using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes a table as an XLSX workbook (Office Open XML), part after part, so no workbook is built in memory. The first sheet
/// holds the table alone, from its first cell on; the second one says what the file is, or how to fill it in.
/// </summary>
internal static class ReportWorkbook
{
    /// <summary>
    /// The longest name of a sheet (the limit of Excel).
    /// </summary>
    private const int LongestName = 31;

    /// <summary>
    /// The namespace of the relationships a part names.
    /// </summary>
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The namespace of the terms of Dublin Core.
    /// </summary>
    private const string TermsNamespace = "http://purl.org/dc/terms/";

    /// <summary>
    /// The namespace of the names of Dublin Core.
    /// </summary>
    private const string NamesNamespace = "http://purl.org/dc/elements/1.1/";

    /// <summary>
    /// The parts that are the same in every file: their names and contents.
    /// </summary>
    private static readonly (string Name, string Content)[] FixedParts =
    [
        ("[Content_Types].xml", """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/><Override PartName="/docProps/app.xml" ContentType="application/vnd.openxmlformats-officedocument.extended-properties+xml"/></Types>
            """),
        ("_rels/.rels", """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/><Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties" Target="docProps/app.xml"/></Relationships>
            """),
        ("xl/_rels/workbook.xml.rels", """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/><Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>
            """),
        ("xl/styles.xml", ReportWorkbookStyles.Part()),
    ];

    /// <summary>
    /// How the parts are written.
    /// </summary>
    private static readonly XmlWriterSettings Settings = new() { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), NewLineHandling = NewLineHandling.None };

    /// <summary>
    /// Writes a workbook.
    /// </summary>
    /// <param name="output">Where the file goes; it stays open.</param>
    /// <param name="table">The table.</param>
    /// <param name="origin">Where the file comes from; a file for an import says nothing of the moment and the person.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static void Write(Stream output, ReportTable table, ReportOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(origin);

        // The parts carry the moment of the report, not that of the clock: the same report gives the same bytes.
        var moment = table.IsForImport ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) : TimeZoneInfo.ConvertTime(origin.Moment, KyivTime.Zone);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (name, content) in FixedParts)
        {
            using var part = Open(archive, name, moment);
            part.Write(Encoding.UTF8.GetBytes(content));
        }

        WritePart(archive, "docProps/core.xml", moment, xml => WriteCore(xml, table, origin));
        WritePart(archive, "docProps/app.xml", moment, xml => WriteApplication(xml, table.IsForImport ? null : origin.Organization));
        WritePart(archive, "xl/workbook.xml", moment, xml => WriteSheets(xml, table));
        WritePart(archive, "xl/worksheets/sheet1.xml", moment, xml => new ReportWorkbookSheet(xml).WriteTable(table, cancellationToken));
        WritePart(archive, "xl/worksheets/sheet2.xml", moment, xml => new ReportWorkbookSheet(xml).WriteAbout(table.Title, table.IsForImport ? table.Facts : About(table, origin), table.Note));
    }

    /// <summary>
    /// What the second sheet says about a file.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="origin">Where the file comes from.</param>
    /// <returns>The facts.</returns>
    private static List<ReportFact> About(ReportTable table, ReportOrigin origin)
    {
        var facts = new List<ReportFact>();
        if (!string.IsNullOrWhiteSpace(origin.Organization))
        {
            facts.Add(new ReportFact(Texts.T("Організація"), origin.Organization));
        }

        facts.Add(new ReportFact(Texts.In("report", "Сформовано"), Texts.T("{0} за Києвом", ReportValues.Moment(origin.Moment))));
        if (!string.IsNullOrWhiteSpace(origin.Person))
        {
            facts.Add(new ReportFact(Texts.In("report", "Ким сформовано"), origin.Person));
        }

        facts.Add(new ReportFact(Texts.In("report", "Рядків у таблиці"), table.Rows.Count.ToString("#,0", CultureInfo.CurrentCulture)));
        facts.AddRange(table.Facts);
        return facts;
    }

    /// <summary>
    /// Adds a part.
    /// </summary>
    /// <param name="archive">The package.</param>
    /// <param name="name">Its name.</param>
    /// <param name="moment">Its moment.</param>
    /// <returns>Its content.</returns>
    private static Stream Open(ZipArchive archive, string name, DateTimeOffset moment)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = moment;
        return entry.Open();
    }

    /// <summary>
    /// Adds a part written element by element.
    /// </summary>
    /// <param name="archive">The package.</param>
    /// <param name="name">Its name.</param>
    /// <param name="moment">Its moment.</param>
    /// <param name="write">Writes it.</param>
    private static void WritePart(ZipArchive archive, string name, DateTimeOffset moment, Action<XmlWriter> write)
    {
        using var part = Open(archive, name, moment);
        using var xml = XmlWriter.Create(part, Settings);
        xml.WriteStartDocument(standalone: true);
        write(xml);
        xml.WriteEndDocument();
    }

    /// <summary>
    /// Writes the part that names the sheets, the heading repeated in print and the range of the filter.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <param name="table">The table.</param>
    private static void WriteSheets(XmlWriter xml, ReportTable table)
    {
        var name = NameOf(table.Title);
        var about = table.IsForImport ? Texts.In("report", "Інструкція") : Texts.In("report", "Про файл");
        if (string.Equals(name, about, StringComparison.OrdinalIgnoreCase))
        {
            about += " 2";
        }

        xml.WriteStartElement("workbook", ReportWorkbookSheet.Namespace);
        xml.WriteStartElement("sheets", ReportWorkbookSheet.Namespace);
        WriteSheet(name, "1");
        WriteSheet(about, "2");
        xml.WriteEndElement();
        xml.WriteStartElement("definedNames", ReportWorkbookSheet.Namespace);
        var sheet = $"'{name.Replace("'", "''", StringComparison.Ordinal)}'";
        var last = ReportWorkbookSheet.ColumnOf(table.Columns.Count);
        WriteName("_xlnm._FilterDatabase", string.Create(CultureInfo.InvariantCulture, $"{sheet}!$A$1:${last}${table.Rows.Count + 1}"), isHidden: true);
        WriteName("_xlnm.Print_Titles", $"{sheet}!$1:$1", isHidden: false);
        xml.WriteEndElement();
        xml.WriteEndElement();

        void WriteSheet(string title, string number)
        {
            xml.WriteStartElement("sheet", ReportWorkbookSheet.Namespace);
            xml.WriteAttributeString("name", title);
            xml.WriteAttributeString("sheetId", number);
            xml.WriteAttributeString("r", "id", RelationshipNamespace, $"rId{number}");
            xml.WriteEndElement();
        }

        void WriteName(string title, string range, bool isHidden)
        {
            xml.WriteStartElement("definedName", ReportWorkbookSheet.Namespace);
            xml.WriteAttributeString("name", title);
            xml.WriteAttributeString("localSheetId", "0");
            if (isHidden)
            {
                xml.WriteAttributeString("hidden", "1");
            }

            xml.WriteString(range);
            xml.WriteEndElement();
        }
    }

    /// <summary>
    /// The name of the sheet with the table: the title without the characters Excel does not take there.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The name.</returns>
    private static string NameOf(string title)
    {
        var name = string.Concat(ReportCells.Printable(title).Select(static c => c is '[' or ']' or ':' or '*' or '?' or '/' or '\\' || char.IsControl(c) ? ' ' : c));
        name = ReportCells.Printable(name.Trim(' ', '\''), LongestName).Trim(' ', '\'');
        return name.Length == 0 ? Texts.In("report", "Дані") : name;
    }

    /// <summary>
    /// Writes what is known about the file: its title, its author — the cabinet — and its moment.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <param name="table">The table.</param>
    /// <param name="origin">Where the file comes from.</param>
    private static void WriteCore(XmlWriter xml, ReportTable table, ReportOrigin origin)
    {
        xml.WriteStartElement("cp", "coreProperties", "http://schemas.openxmlformats.org/package/2006/metadata/core-properties");
        xml.WriteElementString("dc", "title", NamesNamespace, ReportCells.Printable(table.Title));
        xml.WriteElementString("dc", "creator", NamesNamespace, HouseStyle.CabinetName);
        xml.WriteElementString("dc", "language", NamesNamespace, Languages.CultureOf(Languages.Current));
        if (!table.IsForImport)
        {
            xml.WriteStartElement("dcterms", "created", TermsNamespace);
            xml.WriteAttributeString("xsi", "type", "http://www.w3.org/2001/XMLSchema-instance", "dcterms:W3CDTF");
            xml.WriteString(origin.Moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    /// <summary>
    /// Writes the program and the organization of the file.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <param name="organization">The organization, if it is named.</param>
    private static void WriteApplication(XmlWriter xml, string? organization)
    {
        const string Namespace = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
        xml.WriteStartElement("Properties", Namespace);
        xml.WriteElementString("Application", Namespace, "ODC");
        if (!string.IsNullOrWhiteSpace(organization))
        {
            xml.WriteElementString("Company", Namespace, ReportCells.Printable(organization));
        }

        xml.WriteEndElement();
    }
}
