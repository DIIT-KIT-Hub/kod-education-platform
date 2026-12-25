using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The file the cabinet makes itself: from a template or from a text the author wrote here. Whatever changes in the document
/// may change its file, so the document awaits a new one after every change and is not sent before it is made.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Maximum length of <see cref="BodyHtml"/> (200 KB of markup).
    /// </summary>
    public const int BodyHtmlMaxLength = 200 * 1024;

    /// <summary>
    /// Length of <see cref="ComposedFrom"/>.
    /// </summary>
    public const int ComposedFromLength = 64;

    /// <summary>
    /// Gets the template the file is made from.
    /// </summary>
    public Guid? TemplateId { get; private set; }

    /// <summary>
    /// Gets the text the file is made of (clean HTML of the cabinet's editor), seen by the author only.
    /// </summary>
    [AuditMask]
    public string? BodyHtml { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the file is to be made anew before the document may be sent.
    /// </summary>
    public bool AwaitsFile { get; private set; }

    /// <summary>
    /// Gets the digest of the content the current file was made of.
    /// </summary>
    [AuditIgnore]
    public string? ComposedFrom { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the cabinet makes the file.
    /// </summary>
    public bool IsComposed => TemplateId is not null || BodyHtml is not null;

    /// <summary>
    /// Says that a document is not sent before its file is made.
    /// </summary>
    /// <returns>The message.</returns>
    public static string AwaitsFileMessage() => Texts.T("Файл документа ще не сформовано за останніми змінами. Сформуйте його, перегляньте й лише тоді надсилайте документ.");

    /// <summary>
    /// Sets what the file is made of: a document whose file the cabinet makes awaits a new one from now on.
    /// </summary>
    /// <param name="source">The template or the text; neither for an uploaded file.</param>
    /// <exception cref="DomainException">Both are given, or the text is too long.</exception>
    public void MakeFrom(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureEditable();
        if (source is { TemplateId: not null, BodyHtml: not null })
        {
            throw new DomainException(Texts.T("Оберіть щось одне: файл, шаблон або текст, написаний у кабінеті."));
        }

        if (IsAnnex && !source.IsEmpty)
        {
            throw new DomainException(Texts.T("Файл додатка можна лише завантажити."));
        }

        if (!source.IsEmpty)
        {
            EnsureFileMayChange();
        }

        TemplateId = source.TemplateId;
        BodyHtml = Guard.OptionalText(source.BodyHtml, BodyHtmlMaxLength, "Текст документа");
        AwaitsFile = IsComposed;
        if (!IsComposed)
        {
            ComposedFrom = null;
        }
    }

    /// <summary>
    /// Asks for a new file of a text written in the cabinet: something its letterhead prints changed.
    /// </summary>
    internal void AwaitNewFile()
    {
        EnsureEditable();
        AwaitsFile |= BodyHtml is not null;
    }

    /// <summary>
    /// Whether the current file was made of a content.
    /// </summary>
    /// <param name="digest">The digest of the content.</param>
    /// <returns>Whether it was.</returns>
    public bool IsComposedFrom(string digest) => ComposedFrom is not null && string.Equals(ComposedFrom, digest, StringComparison.Ordinal);

    /// <summary>
    /// Takes the current file for the one made of the document as it is now.
    /// </summary>
    /// <param name="digest">The digest of the content it was made of.</param>
    public void AcceptComposition(string digest)
    {
        EnsureEditable();
        if (!IsComposed)
        {
            throw new InvalidOperationException("The file of this document is an uploaded one.");
        }

        ComposedFrom = digest;
        AwaitsFile = false;
    }
}
