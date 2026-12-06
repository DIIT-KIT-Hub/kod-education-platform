namespace ODC.Modules.Organizations.Contracts.Dtos;

/// <summary>
/// The kinds of content the card of an organization shows.
/// </summary>
public static class ContentKinds
{
    /// <summary>
    /// Documents (with their statuses).
    /// </summary>
    public const string Documents = "documents";

    /// <summary>
    /// News articles.
    /// </summary>
    public const string News = "news";

    /// <summary>
    /// Chats.
    /// </summary>
    public const string Chats = "chats";

    /// <summary>
    /// Files signed with the file signing tool and kept for their signers.
    /// </summary>
    public const string SignedFiles = "signed-files";
}
