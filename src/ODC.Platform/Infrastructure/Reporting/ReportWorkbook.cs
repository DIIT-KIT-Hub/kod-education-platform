using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes a table as an XLSX workbook (Office Open XML), part after part, so no workbook is built in memory. The first sheet
/// holds the table alone, from its first cell on (more sheets when the table is longer than a sheet of Excel); the last one
/// says what the file is, or how to fill it in.
/// </summary>
internal static class ReportWorkbook
{
    /// <summary>
    /// The longest name of a sheet (the limit of Excel).
    /// </summary>
    private const int LongestName = 31;

    /// <summary>
    /// The beginning of the media types of the parts of a workbook.
    /// </summary>
    private const string PartType = "application/vnd.openxmlformats-officedocument.spreadsheetml";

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
        ("_rels/.rels", """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/><Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties" Target="docProps/app.xml"/></Relationships>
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
    /// <param name="sheetRows">The most rows of a sheet without its heading.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static void Write(Stream output, ReportTable table, ReportOrigin origin, int sheetRows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(origin);

        // The parts carry the moment of the report, not that of the clock: the same report gives the same bytes.
        var moment = table.IsForImport ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) : TimeZoneInfo.ConvertTime(origin.Moment, KyivTime.Zone);
        var sheets = RowRange.Divide(table.Rows, sheetRows);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (name, content) in FixedParts.Prepend(("[Content_Types].xml", TypesOf(sheets.Count + 1))).Append(("xl/_rels/workbook.xml.rels", RelationshipsOf(sheets.Count + 1))))
        {
            using var part = Open(archive, name, moment);
            part.Write(Encoding.UTF8.GetBytes(content));
        }

        WritePart(archive, "docProps/core.xml", moment, xml => WriteCore(xml, table, origin));
        WritePart(archive, "docProps/app.xml", moment, xml => WriteApplication(xml, table.IsForImport ? null : origin.Organization));
        WritePart(archive, "xl/workbook.xml", moment, xml => WriteSheets(xml, table, sheets));
        for (var i = 0; i < sheets.Count; i++)
        {
            var isFirst = i == 0;
            var part = table with { Rows = sheets[i] };
            WritePart(archive, SheetOf(i + 1), moment, xml => new ReportWorkbookSheet(xml).WriteTable(part, isFirst, cancellationToken));
        }

        WritePart(archive, SheetOf(sheets.Count + 1), moment, xml => new ReportWorkbookSheet(xml).WriteAbout(table.Title, table.IsForImport ? table.Facts : About(table, origin), table.Note));
    }

    /// <summary>
    /// The part of a sheet.
    /// </summary>
    /// <param name="number">The number of the sheet, from one.</param>
    /// <returns>Its name in the package.</returns>
    private static string SheetOf(int number) => string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{number}.xml");

    /// <summary>
    /// The part that tells what every part is.
    /// </summary>
    /// <param name="sheets">How many sheets there are.</param>
    /// <returns>The part.</returns>
    private static string TypesOf(int sheets)
    {
        var worksheets = string.Concat(Enumerable.Range(1, sheets).Select(static number => $"""<Override PartName="/{SheetOf(number)}" ContentType="{PartType}.worksheet+xml"/>"""));
        return $"""
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{PartType}.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="{PartType}.styles+xml"/>{worksheets}<Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/><Override PartName="/docProps/app.xml" ContentType="application/vnd.openxmlformats-officedocument.extended-properties+xml"/></Types>
            """;
    }

    /// <summary>
    /// The part that leads from the workbook to its sheets and styles.
    /// </summary>
    /// <param name="sheets">How many sheets there are.</param>
    /// <returns>The part.</returns>
    private static string RelationshipsOf(int sheets)
    {
        var worksheets = string.Concat(Enumerable.Range(1, sheets).Select(static number => string.Create(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{number}" Type="{RelationshipNamespace}/worksheet" Target="worksheets/sheet{number}.xml"/>""")));
        return string.Create(CultureInfo.InvariantCulture, $"""
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">{worksheets}<Relationship Id="rId{sheets + 1}" Type="{RelationshipNamespace}/styles" Target="styles.xml"/></Relationships>
            """);
    }

    /// <summary>
    /// What the last sheet says about a file.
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
    /// <param name="sheets">The rows of each sheet.</param>
    private static void WriteSheets(XmlWriter xml, ReportTable table, IReadOnlyList<IReadOnlyList<IReadOnlyList<object?>>> sheets)
    {
        var name = NameOf(table.Title);
        List<string> names = sheets.Count == 1
            ? [name]
            : [.. sheets.Select((_, index) => string.Create(CultureInfo.InvariantCulture, $"{index + 1}. {name}")).Select(static numbered => numbered.Length > LongestName ? numbered[..LongestName].TrimEnd(' ', '\'') : numbered)];
        var about = table.IsForImport ? Texts.In("report", "Інструкція") : Texts.In("report", "Про файл");
        if (string.Equals(name, about, StringComparison.OrdinalIgnoreCase))
        {
            about += " 2";
        }

        xml.WriteStartElement("workbook", ReportWorkbookSheet.Namespace);
        xml.WriteStartElement("sheets", ReportWorkbookSheet.Namespace);
        for (var i = 0; i < names.Count; i++)
        {
            WriteSheet(names[i], i + 1);
        }

        WriteSheet(about, names.Count + 1);
        xml.WriteEndElement();
        xml.WriteStartElement("definedNames", ReportWorkbookSheet.Namespace);
        var last = ReportWorkbookSheet.ColumnOf(table.Columns.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var range = string.Create(CultureInfo.InvariantCulture, $"{Quoted(names[i])}!$A$1:${last}${sheets[i].Count + 1}");
            WriteName("_xlnm._FilterDatabase", i, range, isHidden: true);
        }

        for (var i = 0; i < names.Count; i++)
        {
            WriteName("_xlnm.Print_Titles", i, $"{Quoted(names[i])}!$1:$1", isHidden: false);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();

        static string Quoted(string sheet) => $"'{sheet.Replace("'", "''", StringComparison.Ordinal)}'";

        void WriteSheet(string title, int number)
        {
            xml.WriteStartElement("sheet", ReportWorkbookSheet.Namespace);
            xml.WriteAttributeString("name", title);
            xml.WriteAttributeString("sheetId", XmlConvert.ToString(number));
            xml.WriteAttributeString("r", "id", RelationshipNamespace, $"rId{XmlConvert.ToString(number)}");
            xml.WriteEndElement();
        }

        void WriteName(string title, int sheet, string range, bool isHidden)
        {
            xml.WriteStartElement("definedName", ReportWorkbookSheet.Namespace);
            xml.WriteAttributeString("name", title);
            xml.WriteAttributeString("localSheetId", XmlConvert.ToString(sheet));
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
