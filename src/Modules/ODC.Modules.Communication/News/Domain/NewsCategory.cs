namespace ODC.Modules.Communication.News.Domain;

/// <summary>
/// A category of the cabinet's news (master table <c>news_categories</c>): reference data the migration writes, so every
/// database has the same rows with the same keys. An article points at one by <see cref="NewsArticle.CategoryId"/>.
/// </summary>
public sealed class NewsCategory
{
    /// <summary>
    /// Maximum length of <see cref="Code"/>.
    /// </summary>
    public const int CodeMaxLength = 32;

    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewsCategory"/> class.
    /// </summary>
    /// <param name="id">The key, fixed by the release that brings the category.</param>
    /// <param name="code">The stable code the API and the addresses use.</param>
    /// <param name="name">The Ukrainian name (translated when shown).</param>
    /// <param name="sortOrder">The place in lists.</param>
    internal NewsCategory(short id, string code, string name, short sortOrder)
    {
        Id = id;
        Code = code;
        Name = name;
        SortOrder = sortOrder;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NewsCategory"/> class for EF Core materialization.
    /// </summary>
    private NewsCategory()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the key.
    /// </summary>
    public short Id { get; private set; }

    /// <summary>
    /// Gets the stable code (lower-case latin letters and dashes) the API and the addresses use.
    /// </summary>
    public string Code { get; private set; }

    /// <summary>
    /// Gets the Ukrainian name; the interface shows its translation.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the place in lists (tabs of the feed, the editor's choice).
    /// </summary>
    public short SortOrder { get; private set; }
}
