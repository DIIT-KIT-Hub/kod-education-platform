using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Makes the file of a document: a filled template, made a PDF where the server has a converter, or the PDF of a text
/// written in the cabinet. It changes nothing: the caller stores the file.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="facts">What the document tells of itself.</param>
/// <param name="letterheads">What the letterhead of its type prints.</param>
/// <param name="storage">The private file storage.</param>
/// <param name="lane">The server's places for making files.</param>
/// <param name="converter">Makes a PDF of a filled template.</param>
internal sealed class DocumentComposer(OrganizationDbContext db, CompositionFactsReader facts, LetterheadTextReader letterheads, IFileStorage storage, ConversionLane lane, IDocumentConverter converter)
{
    /// <summary>
    /// The longest name of a made file without its extension.
    /// </summary>
    private const int NameLength = 100;

    /// <summary>
    /// The characters no name of a file may have on any system.
    /// </summary>
    private const string Forbidden = "\\/:*?\"<>|";

    /// <summary>
    /// The name of a made file: the title of the document without what a file system refuses.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="extension">The extension with its point.</param>
    /// <returns>The name.</returns>
    public static string FileNameOf(string title, string extension)
    {
        ArgumentNullException.ThrowIfNull(title);
        var name = new StringBuilder();
        foreach (var rune in title.EnumerateRunes())
        {
            if (name.Length >= NameLength)
            {
                break;
            }

            _ = Rune.IsControl(rune) || (rune.IsAscii && Forbidden.Contains((char)rune.Value, StringComparison.Ordinal)) ? name.Append('_') : name.Append(rune);
        }

        var trimmed = name.ToString().Trim(' ', '.');
        return (trimmed.Length == 0 ? "Документ" : trimmed) + extension;
    }

    /// <summary>
    /// Makes the file a new document has until its own is made: it needs the number and the day of registration, which the
    /// document gets only as it is saved.
    /// </summary>
    /// <param name="title">The title of the document.</param>
    /// <returns>The upload to keep.</returns>
    public static FileUpload Placeholder(string title)
    {
        var text = new TextDocument(
            "Файл документа ще не сформовано",
            string.Empty,
            null,
            string.Empty,
            "<p>Цей документ зберегли, але його файл ще не сформовано. Автор має відкрити документ для редагування й сформувати файл, перш ніж надсилати документ учасникам маршруту.</p>");
        var content = TextDocumentPdf.Write(text, PdfFonts.Embedded);
        return new FileUpload(new MemoryStream(content, writable: false), FileNameOf(title, ".pdf"), "application/pdf", content.Length);
    }

    /// <summary>
    /// Makes the file of a document.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or why it cannot be made.</returns>
    public async Task<Result<ComposedFile>> ComposeAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var known = await facts.ReadAsync(document, cancellationToken);

        // A template is prepared whole in an office program, so it brings a letterhead of its own.
        var letterhead = document.TemplateId is null ? await letterheads.ReadAsync(document, known, cancellationToken) : null;
        byte[]? template = null;
        if (document.TemplateId is { } templateId)
        {
            var read = await ReadTemplateAsync(templateId, document.DocumentTypeId, cancellationToken);
            if (!read.IsSuccess)
            {
                return read.Error;
            }

            template = read.Value;
        }

        using var turn = await lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return ConversionLane.Busy();
        }

        try
        {
            return template is null
                ? WriteText(document, known, letterhead)
                : await FillAsync(document, template, known, cancellationToken);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
    }

    /// <summary>
    /// Makes the PDF of a text.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="known">What it tells of itself.</param>
    /// <param name="letterhead">What the letterhead of its type prints, if any.</param>
    /// <returns>The file.</returns>
    private static ComposedFile WriteText(Document document, CompositionFacts known, LetterheadText? letterhead)
    {
        var text = new TextDocument(known.Title, known.Number, known.Day, known.Organization, document.BodyHtml ?? string.Empty, letterhead);
        var digest = text.Digest();
        return new ComposedFile(document.IsComposedFrom(digest) ? null : TextDocumentPdf.Write(text, PdfFonts.Embedded), ".pdf", digest);
    }

    /// <summary>
    /// Fills a template in and makes it a PDF where the server can.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="template">The bytes of the template.</param>
    /// <param name="known">What the document tells of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the failure of the converter.</returns>
    private async Task<Result<ComposedFile>> FillAsync(Document document, byte[] template, CompositionFacts known, CancellationToken cancellationToken)
    {
        var package = DocxPackage.Read(template);
        TemplateFiller.Fill(package, known.Values);

        // The same content with another kind of file is another file: a converter installed since makes a PDF of it.
        var digest = TextDocument.DigestOf([package.Digest(), converter.IsConfigured ? "pdf" : "docx"]);
        var extension = converter.IsConfigured ? ".pdf" : DocumentTemplateService.Extension;
        if (document.IsComposedFrom(digest))
        {
            return new ComposedFile(null, extension, digest);
        }

        var filled = package.Write();
        if (!converter.IsConfigured)
        {
            return new ComposedFile(filled, extension, digest);
        }

        var converted = await converter.ToPdfAsync(filled, cancellationToken);
        return converted.IsSuccess ? new ComposedFile(converted.Value, extension, digest) : converted.Error;
    }

    /// <summary>
    /// Reads the file of a template that can be filled in as its type stands now.
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="typeId">The type of the document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes, or the refusal.</returns>
    private async Task<Result<byte[]>> ReadTemplateAsync(Guid id, Guid typeId, CancellationToken cancellationToken)
    {
        var template = await db.DocumentTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (template is null || template.DocumentTypeId != typeId)
        {
            return Error.Validation(Texts.T("Оберіть шаблон зі списку."));
        }

        var type = await db.DocumentTypes.AsNoTracking().FirstAsync(t => t.Id == typeId, cancellationToken);
        try
        {
            template.EnsureUsable(type.Fields);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        await using var stream = await storage.OpenReadAsync(template.File.StorageKey, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}
