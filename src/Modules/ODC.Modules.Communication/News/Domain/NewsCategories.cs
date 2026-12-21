namespace ODC.Modules.Communication.News.Domain;

/// <summary>
/// The categories of the cabinet's news: the rows of <c>news_categories</c>, written by the migration. A new category
/// comes with a release: a row here (a key never used before) and a migration that inserts it.
/// </summary>
public static class NewsCategories
{
    /// <summary>
    /// The key of «Нові можливості»: what changed in the cabinet.
    /// </summary>
    public const short Feature = 1;

    /// <summary>
    /// The key of «Технічні роботи»: when the cabinet will be unavailable.
    /// </summary>
    public const short Maintenance = 2;

    /// <summary>
    /// The key of «Інструкції»: how to do something.
    /// </summary>
    public const short Guide = 3;

    /// <summary>
    /// The key of «Безпека»: keys, passwords and sign-in.
    /// </summary>
    public const short Security = 4;

    /// <summary>
    /// The key of «Законодавство»: changes in the rules on electronic documents and signatures.
    /// </summary>
    public const short Legislation = 5;

    /// <summary>
    /// The key of «Оголошення»: anything else every user should know.
    /// </summary>
    public const short Announcement = 6;

    /// <summary>
    /// Gets every category in its order.
    /// </summary>
    public static IReadOnlyList<NewsCategory> All { get; } =
    [
        new(Feature, "feature", "Нові можливості", 1),
        new(Maintenance, "maintenance", "Технічні роботи", 2),
        new(Guide, "guide", "Інструкції", 3),
        new(Security, "security", "Безпека", 4),
        new(Legislation, "legislation", "Законодавство", 5),
        new(Announcement, "announcement", "Оголошення", 6),
    ];
}
