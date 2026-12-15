namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Why the signing relay refused a request before anything left the server (<see cref="RelayLane.CountRefusal"/>).
/// </summary>
internal enum RelayRefusal
{
    /// <summary>Every turn of the lane stayed taken.</summary>
    Busy,

    /// <summary>The person already holds their share of the lane.</summary>
    OverShare,

    /// <summary>The bodies of the other requests hold all the memory kept for them.</summary>
    Memory,

    /// <summary>The browser sent its body too slowly.</summary>
    SlowBody,
}
