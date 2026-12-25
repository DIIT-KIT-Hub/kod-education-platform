using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Checks what an author wants the file of a document made of, before anything is saved.
/// </summary>
/// <param name="templates">The shared rules of the templates.</param>
/// <param name="sanitizer">Cleans the text.</param>
internal sealed class DocumentSources(DocumentTemplateService templates, IRichTextSanitizer sanitizer)
{
    /// <summary>
    /// Checks the source of a new document.
    /// </summary>
    /// <param name="source">The template or the text, when the request names one.</param>
    /// <param name="hasFile">Whether the request brings a file.</param>
    /// <param name="submit">Whether the document is to be sent at once.</param>
    /// <param name="typeId">The type of the document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The source with a clean text (empty for an uploaded file), or the refusal.</returns>
    public async Task<Result<DocumentSource>> CheckNewAsync(DocumentSource? source, bool hasFile, bool submit, Guid typeId, CancellationToken cancellationToken)
    {
        if (!hasFile && source is not { IsEmpty: false })
        {
            return Error.Validation(Texts.T("Додайте файл документа, оберіть шаблон або напишіть текст документа."));
        }

        return await CheckAsync(source ?? DocumentSource.None, hasFile, submit, typeId, null, cancellationToken);
    }

    /// <summary>
    /// Checks the source of a document that is being changed: without a file and a source it keeps the one it has.
    /// </summary>
    /// <param name="source">The template or the text, when the request names one.</param>
    /// <param name="hasFile">Whether the request brings a new file.</param>
    /// <param name="submit">Whether the document is to be sent at once.</param>
    /// <param name="typeId">The type the document is going to have.</param>
    /// <param name="document">The document as it is.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The source the document is going to have, or the refusal.</returns>
    public Task<Result<DocumentSource>> CheckChangeAsync(DocumentSource? source, bool hasFile, bool submit, Guid typeId, Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var chosen = source ?? DocumentSource.None;
        var kept = hasFile || !chosen.IsEmpty ? chosen : new DocumentSource(document.TemplateId, document.BodyHtml);
        return CheckAsync(kept, hasFile, submit, typeId, document.TemplateId, cancellationToken);
    }

    /// <summary>
    /// Checks a source.
    /// </summary>
    /// <param name="source">The template or the text.</param>
    /// <param name="hasFile">Whether there is a file beside it.</param>
    /// <param name="submit">Whether the document is to be sent.</param>
    /// <param name="typeId">The type of the document.</param>
    /// <param name="current">The template the document has already.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clean source, or the refusal.</returns>
    private async Task<Result<DocumentSource>> CheckAsync(DocumentSource source, bool hasFile, bool submit, Guid typeId, Guid? current, CancellationToken cancellationToken)
    {
        if (source.IsEmpty)
        {
            return DocumentSource.None;
        }

        if (hasFile || (source.TemplateId is not null && source.BodyHtml is not null))
        {
            return Error.Validation(Texts.T("Оберіть щось одне: файл, шаблон або текст, написаний у кабінеті."));
        }

        // The file is made after the save: nobody is sent a document whose file they have not seen made.
        if (submit)
        {
            return Error.Validation(Document.AwaitsFileMessage());
        }

        if (source.TemplateId is { } template)
        {
            return await templates.CheckForDocumentAsync(template, typeId, current, cancellationToken) is { } refused ? refused : source;
        }

        var text = source.BodyHtml ?? string.Empty;
        try
        {
            // The sanitizer walks the elements by recursion: their depth is known before it starts.
            TextDocumentReader.EnsureShallow(text);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        var html = sanitizer.SanitizeDocument(text);
        return string.IsNullOrWhiteSpace(sanitizer.ToText(html)) ? Error.Validation(Texts.T("Напишіть текст документа.")) : source with { BodyHtml = html };
    }
}
