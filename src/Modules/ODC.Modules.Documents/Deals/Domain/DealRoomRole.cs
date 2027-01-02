namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// What a person does in a deal room. Stored by name.
/// </summary>
public enum DealRoomRole
{
    /// <summary>Reads the documents, writes in the chat and offers files.</summary>
    Member,

    /// <summary>Also keeps the members and the documents, decides on the offered files and closes the room: only people of the organization.</summary>
    Lead,
}
