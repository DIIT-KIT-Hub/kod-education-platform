namespace ODC.Modules.Organizations.Contracts.Dtos;

/// <summary>
/// The kinds of content the card of an organization shows.
/// </summary>
public enum ContentKind
{
    /// <summary>
    /// Documents (with their statuses).
    /// </summary>
    Documents,

    /// <summary>
    /// Chats.
    /// </summary>
    Chats,

    /// <summary>
    /// Files signed with the file signing tool and kept for their signers.
    /// </summary>
    SignedFiles,
}
