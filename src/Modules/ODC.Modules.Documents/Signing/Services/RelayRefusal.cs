namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Why the signing relay refused a request before anything left the server (<see cref="RelayLane.CountRefusal"/>).
/// </summary>
internal enum RelayRefusal
{
    /// <summary>The lane had no turn for the request: every one stayed taken, or those beyond people's first ones did.</summary>
    Busy,

    /// <summary>The person already holds their share of the lane.</summary>
    OverShare,

    /// <summary>The bodies of the other requests hold all the memory kept for them.</summary>
    Memory,

    /// <summary>The browser sent its body too slowly.</summary>
    SlowBody,
}
