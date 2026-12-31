using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Pdf;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Writes a sheet or a register as a PDF in the look of <see cref="HouseStyle"/>.
/// </summary>
internal static class ReportPdf
{
    /// <summary>
    /// The space between two records, each of which has a line and a space of its own above it.
    /// </summary>
    private const double RecordGap = 4;

    /// <summary>
    /// Writes a register.
    /// </summary>
    /// <param name="output">Where the file goes; it stays open.</param>
    /// <param name="table">The register.</param>
    /// <param name="choice">The columns it shows (<see cref="Choose"/>).</param>
    /// <param name="origin">Where the file comes from.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static void Write(Stream output, ReportTable table, ReportColumnChoice choice, ReportOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(choice);
        var grid = choice.Of(table);
        var blocks = new List<ReportBlock>();
        if (table.Facts.Count > 0)
        {
            blocks.Add(new ReportFacts(table.Facts));
        }

        blocks.Add(grid);
        var note = string.Join('\n', new[] { table.Note, choice.Left }.Where(static text => !string.IsNullOrWhiteSpace(text)));
        if (note.Length > 0)
        {
            blocks.Add(new ReportText(note, IsMuted: true));
        }

        Write(output, new ReportPaper(table.Title, null, blocks), HouseStyle.RegisterSize, choice.Widths, origin, cancellationToken);
    }

    /// <summary>
    /// Writes a sheet.
    /// </summary>
    /// <param name="output">Where the file goes; it stays open.</param>
    /// <param name="paper">The sheet.</param>
    /// <param name="origin">Where the file comes from.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public static void Write(Stream output, ReportPaper paper, ReportOrigin origin, CancellationToken cancellationToken)
        => Write(output, paper, HouseStyle.GridSize, known: null, origin, cancellationToken);

    /// <summary>
    /// Leaves out the details a page has no room for, the last ones first: a table of every column would break its words. Chosen
    /// once for a whole register, so the files it is divided into show the same columns (review R13-F02).
    /// </summary>
    /// <param name="table">The register with all its rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>What the pages show.</returns>
    public static ReportColumnChoice Choose(ReportTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);

        // Fonts of its own: the file holds only the characters it shows.
        var breaker = new LineBreaker(new PdfFontUse(PdfFonts.Embedded.Regular, showsMissing: true), new PdfFontUse(PdfFonts.Embedded.Bold, showsMissing: true));
        var shown = Enumerable.Range(0, table.Columns.Count).ToList();
        var left = new List<string>();
        var widths = new ReportColumnWidths(table.Columns, table.Rows, breaker, HouseStyle.RegisterSize, cancellationToken);
        while (!widths.FitsPage)
        {
            var last = shown.FindLastIndex(index => table.Columns[index].IsDetail);
            if (last < 0)
            {
                break;
            }

            left.Insert(0, table.Columns[shown[last]].Title);
            shown.RemoveAt(last);
            widths = widths.Without(last);
        }

        return new ReportColumnChoice(shown, widths, left.Count == 0 ? null : Texts.T("На аркуш не вмістилися стовпці: {0}. Вони є у файлах Excel і CSV.", string.Join(", ", left)));
    }

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="output">Where the file goes.</param>
    /// <param name="paper">Its parts.</param>
    /// <param name="gridSize">The size of the text of its tables.</param>
    /// <param name="known">The widths of the columns of its table, when they were measured already.</param>
    /// <param name="origin">Where it comes from.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    private static void Write(Stream output, ReportPaper paper, double gridSize, ReportColumnWidths? known, ReportOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(paper);
        ArgumentNullException.ThrowIfNull(origin);
        using var pdf = new PdfFileWriter(output);
        var regular = new PdfFontUse(PdfFonts.Embedded.Regular, showsMissing: true);
        var bold = new PdfFontUse(PdfFonts.Embedded.Bold, showsMissing: true);
        var breaker = new LineBreaker(regular, bold);
        var grids = paper.Blocks.OfType<ReportGrid>().ToList();
        var widths = new Dictionary<ReportGrid, ReportColumnWidths>(ReferenceEqualityComparer.Instance);
        foreach (var grid in grids)
        {
            widths[grid] = known ?? new ReportColumnWidths(grid.Columns, grid.Rows, breaker, gridSize, cancellationToken);
        }

        var isTagged = grids.Sum(static grid => (long)grid.Rows.Count * grid.Columns.Count) <= ReportStructure.MaxCells;
        var structure = isTagged ? new ReportStructure() : null;
        var pages = new ReportPages(pdf, breaker, widths.Values.Any(static w => w.NeedsLandscape), structure, cancellationToken);
        var sheet = new ReportSheetLayout(pages);
        sheet.LayTitle(paper.Title, paper.Subject, paper.Mark);

        // The explanation that ends a file never takes a page alone: what stands above it goes there with it.
        var note = paper.Blocks.Count > 1 && paper.Blocks[^1] is ReportText { IsMuted: true } last ? HouseStyle.Gap + sheet.HeightOf(last.Text, isMuted: true) : 0;
        var headings = new List<ReportPiece>();
        ReportBlock? previous = null;
        for (var i = 0; i < paper.Blocks.Count; i++)
        {
            var block = paper.Blocks[i];
            cancellationToken.ThrowIfCancellationRequested();
            var piece = Prepare(block, sheet, pages, widths, gridSize);
            if (block is ReportHeading)
            {
                headings.Add(piece);
                continue;
            }

            var follower = i == paper.Blocks.Count - 2 ? note : 0;
            LayHeadings(pages, headings, piece.Lead + follower);
            pages.Skip(block is ReportRecord && previous is ReportRecord ? RecordGap : HouseStyle.Gap);
            piece.Lay(follower);
            previous = block;
        }

        LayHeadings(pages, headings, 0);
        Finish(pdf, pages, structure, (regular, bold), (paper.Title, origin));
    }

    /// <summary>
    /// Lays the headings that waited for what follows them.
    /// </summary>
    /// <param name="pages">The pages.</param>
    /// <param name="headings">The headings, forgotten then.</param>
    /// <param name="follower">The height of what follows that must stay with them.</param>
    private static void LayHeadings(ReportPages pages, List<ReportPiece> headings, double follower)
    {
        for (var i = 0; i < headings.Count; i++)
        {
            pages.Skip(HouseStyle.Gap);
            headings[i].Lay(headings.Skip(i + 1).Sum(static h => h.Lead) + follower);
        }

        headings.Clear();
    }

    /// <summary>
    /// Breaks a part into lines.
    /// </summary>
    /// <param name="block">The part.</param>
    /// <param name="sheet">Lays the parts of a sheet.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="widths">The widths of the columns of the tables.</param>
    /// <param name="gridSize">The size of the text of the tables.</param>
    /// <returns>The part ready to be laid.</returns>
    private static ReportPiece Prepare(ReportBlock block, ReportSheetLayout sheet, ReportPages pages, Dictionary<ReportGrid, ReportColumnWidths> widths, double gridSize)
    {
        switch (block)
        {
            case ReportHeading heading:
                return sheet.Heading(heading.Text);
            case ReportFacts facts:
                return sheet.Facts(facts.Items);
            case ReportText text:
                return sheet.Text(text.Text, text.IsMuted);
            case ReportRecord record:
                return sheet.Record(record);
            case ReportCode code:
                return sheet.Code(code);
            case ReportGrid grid:
                var layout = new ReportGridLayout(pages, grid, widths[grid], gridSize);
                return new ReportPiece(layout.Lead, layout.Lay);
            default:
                throw new ArgumentOutOfRangeException(nameof(block), block, "The PDF writer does not know this part.");
        }
    }

    /// <summary>
    /// Writes the end of the file: the pages, the fonts, the structure, the catalog and what is known about the file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="structure">The structure, if the file has one.</param>
    /// <param name="fonts">The characters in use.</param>
    /// <param name="about">The title and where the file comes from.</param>
    private static void Finish(PdfFileWriter pdf, ReportPages pages, ReportStructure? structure, (PdfFontUse Regular, PdfFontUse Bold) fonts, (string Title, ReportOrigin Origin) about)
    {
        var (numbers, tree, resources) = pages.Finish(about.Origin);
        pdf.Set(resources, string.Create(CultureInfo.InvariantCulture, $"<< /F1 {fonts.Regular.Write(pdf)} 0 R /F2 {fonts.Bold.Write(pdf)} 0 R >>"));
        var marks = structure is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /MarkInfo << /Marked true >> /StructTreeRoot {structure.Write(pdf, numbers)} 0 R");
        var language = Languages.CultureOf(Languages.Current);
        var catalog = pdf.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages {tree} 0 R /Lang ({language}) /ViewerPreferences << /DisplayDocTitle true >>{marks} >>"));
        var local = TimeZoneInfo.ConvertTime(about.Origin.Moment, KyivTime.Zone);
        var offset = $"{(local.Offset < TimeSpan.Zero ? '-' : '+')}{local.Offset.ToString(@"hh\'mm\'", CultureInfo.InvariantCulture)}";
        var info = pdf.Add($"<< /Title {Words(about.Title)} /Author {Words(HouseStyle.CabinetName)} /Creator {Words(HouseStyle.CabinetName)} /Producer (ODC; {HouseStyle.Version}) /CreationDate (D:{local.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}{offset}) >>");
        pdf.Finish(catalog, info);
    }

    /// <summary>
    /// Writes a text of the document information.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text in UTF-16 as hexadecimal digits.</returns>
    private static string Words(string text) => $"<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))}>";
}
