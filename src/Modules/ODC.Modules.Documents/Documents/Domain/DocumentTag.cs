using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A tag of a document: a word its author files it under, alike whatever its case.
/// </summary>
public sealed class DocumentTag : Entity
{
    /// <summary>
    /// Maximum length of a tag.
    /// </summary>
    public const int MaxLength = 40;

    /// <summary>
    /// How many tags a document may have.
    /// </summary>
    public const int MaxPerDocument = 10;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTag"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="tag">The tag, checked by <see cref="Read"/>.</param>
    internal DocumentTag(Guid documentId, string tag)
    {
        DocumentId = documentId;
        Tag = tag;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTag"/> class for EF Core materialization.
    /// </summary>
    private DocumentTag() => Tag = string.Empty;

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the tag.
    /// </summary>
    public string Tag { get; private set; }

    /// <summary>
    /// Checks and normalizes the tags an author gave: trimmed, one space between words, each once.
    /// </summary>
    /// <param name="tags">The tags as they were sent.</param>
    /// <returns>The tags to keep.</returns>
    public static IReadOnlyList<string> Read(IReadOnlyList<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var kept = tags
            .Select(static t => string.Join(' ', (t ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(static t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (kept.Count > MaxPerDocument)
        {
            throw new DomainException(Texts.T("Документ може мати не більше {0} тегів.", MaxPerDocument));
        }

        return kept.Find(static t => t.Length > MaxLength) is { } tooLong
            ? throw new DomainException(Texts.T("Тег «{0}…» не може бути довшим за {1} символів.", tooLong[..MaxLength], MaxLength))
            : kept;
    }
}
