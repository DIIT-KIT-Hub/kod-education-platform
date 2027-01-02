namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// The life of a deal room. Stored by name.
/// </summary>
public enum DealRoomState
{
    /// <summary>Its people work in it.</summary>
    Open,

    /// <summary>Nothing new is added; its members read what it holds.</summary>
    Closed,

    /// <summary>Put away: only people of the organization it belongs to read it.</summary>
    Archived,
}
