namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// Which documents a list shows. An archived document is only in <see cref="Archive"/>, never in a working list.
/// </summary>
public enum DocumentScope
{
    /// <summary>Every document visible to the user.</summary>
    Accessible = 0,

    /// <summary>Documents waiting for the user right now: for their signature, approval or acknowledgement.</summary>
    AwaitingMe = 1,

    /// <summary>Documents authored by the user.</summary>
    Authored = 2,

    /// <summary>Documents where the user is on the route.</summary>
    Involved = 3,

    /// <summary>Documents the user has signed.</summary>
    SignedByMe = 4,

    /// <summary>Archived documents visible to the user.</summary>
    Archive = 5,
}
