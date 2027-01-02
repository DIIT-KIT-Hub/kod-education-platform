namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// What a line of the timeline of a deal room says. Stored by name.
/// </summary>
public enum DealRoomEventKind
{
    /// <summary>The room was created.</summary>
    Created,

    /// <summary>A person was let in.</summary>
    MemberAdded,

    /// <summary>A person was taken out.</summary>
    MemberRemoved,

    /// <summary>A person left by themselves, or left the organization.</summary>
    MemberLeft,

    /// <summary>A document was added.</summary>
    DocumentAdded,

    /// <summary>A document was taken out.</summary>
    DocumentRemoved,

    /// <summary>A member offered a file.</summary>
    OfferMade,

    /// <summary>An offered file became a document.</summary>
    OfferAccepted,

    /// <summary>An offered file was declined.</summary>
    OfferDeclined,

    /// <summary>Nobody decided on an offered file in time.</summary>
    OfferExpired,

    /// <summary>The room was closed.</summary>
    Closed,

    /// <summary>The room was opened again.</summary>
    Reopened,

    /// <summary>The room was put into the archive.</summary>
    Archived,
}
