using System.Globalization;
using System.Text;
using ODC.Modules.Documents.Composition.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Writes a text of the cabinet as a PDF: the title, the date and the number above it, the organization at the top and
/// «Сторінка N з M» at the bottom of every page, or the letterhead of its type. The same text gives the same pages: no moment but the document's own is
/// written into the file.
/// </summary>
internal static class TextDocumentPdf
{
    /// <summary>
    /// Writes the PDF.
    /// </summary>
    /// <param name="document">The text and what is printed around it.</param>
    /// <param name="fonts">The fonts.</param>
    /// <returns>The bytes of the file.</returns>
    /// <exception cref="DomainException">The text has characters the fonts lack, or takes too many pages.</exception>
    public static byte[] Write(TextDocument document, PdfFonts fonts)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fonts);
        var regular = new PdfFontUse(fonts.Regular);
        var bold = new PdfFontUse(fonts.Bold);
        var breaker = new LineBreaker(regular, bold);
        var pages = new PageWriter(breaker);
        if (document.Letterhead is { } letterhead)
        {
            new LetterheadPages(pages, breaker).Lay(document, letterhead);
        }
        else
        {
            LayPlain(document, pages);
        }

        if (breaker.Missing.Count > 0)
        {
            throw new DomainException(Texts.T("Шрифт документа не має символів: {0}. Замініть або приберіть їх.", string.Join(' ', breaker.Missing.Take(10).Select(char.ConvertFromUtf32))));
        }

        var pdf = new PdfObjectWriter();
        var tree = pdf.Reserve();
        var resources = pdf.Reserve();
        var numbers = new List<int>();
        foreach (var page in pages.Pages)
        {
            var content = pdf.AddStream(Encoding.ASCII.GetBytes(page.ToString()));
            numbers.Add(pdf.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent {tree} 0 R /MediaBox [0 0 {PageWriter.PageWidth} {PageWriter.PageHeight}] /Resources {resources} 0 R /Contents {content} 0 R >>")));
        }

        pdf.Set(tree, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {numbers.Count} /Kids [{string.Join(' ', numbers.Select(static n => $"{n} 0 R"))}] >>"));

        // A font nothing is written with is left out: its table of widths would be empty.
        var used = new List<string> { string.Create(CultureInfo.InvariantCulture, $"/F1 {regular.Write(pdf)} 0 R") };
        if (!bold.IsEmpty)
        {
            used.Add(string.Create(CultureInfo.InvariantCulture, $"/F2 {bold.Write(pdf)} 0 R"));
        }

        pdf.Set(resources, $"<< /Font << {string.Join(' ', used)} >> >>");
        var catalog = pdf.Add(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Pages {tree} 0 R /Lang (uk-UA) /ViewerPreferences << /DisplayDocTitle true >> >>"));
        var moment = document.Day is { } registered ? string.Create(CultureInfo.InvariantCulture, $" /CreationDate (D:{registered:yyyyMMdd}000000Z)") : string.Empty;
        var info = pdf.Add($"<< /Title <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(document.Title))}> /Producer (ODC){moment} >>");
        return pdf.Write(catalog, info, document.Digest()[..32]);
    }

    /// <summary>
    /// Lays a document whose type has no letterhead.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">The pages.</param>
    private static void LayPlain(TextDocument document, PageWriter pages)
    {
        pages.Lay([new TextParagraph([new TextSpan(document.Title, TextStyle.Bold)], TextAlignment.Center, 1, 0, null)]);
        if (document.Day is { } day)
        {
            pages.LaySides(UkrainianDates.Long(day), $"№ {document.Number}");
        }

        pages.Lay([new TextParagraph([], TextAlignment.Left, 0, 0, null), .. TextDocumentReader.Read(document.Html)]);
        pages.Finish(document.Organization);
    }
}
