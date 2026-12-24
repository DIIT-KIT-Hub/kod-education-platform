using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A tag of a <see cref="SentVersion"/>.
/// </summary>
public sealed class SentVersionTag : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionTag"/> class.
    /// </summary>
    /// <param name="sentVersionId">The sent version.</param>
    /// <param name="tag">The tag.</param>
    internal SentVersionTag(Guid sentVersionId, string tag)
    {
        SentVersionId = sentVersionId;
        Tag = tag;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersionTag"/> class for EF Core materialization.
    /// </summary>
    private SentVersionTag() => Tag = string.Empty;

    /// <summary>
    /// Gets the identifier of the sent version.
    /// </summary>
    public Guid SentVersionId { get; private set; }

    /// <summary>
    /// Gets the tag.
    /// </summary>
    public string Tag { get; private set; }
}
