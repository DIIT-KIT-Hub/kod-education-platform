namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Why a signature of a document no longer counts.
/// </summary>
public enum AnnulmentReason
{
    /// <summary>
    /// The author replaced the document's file: the signature was made on the previous one.
    /// </summary>
    FileReplaced = 0,

    /// <summary>
    /// The author took the signer off the route (in a cumulative format the signatures added after it go too).
    /// </summary>
    RouteChanged = 1,

    /// <summary>
    /// The author chose another signature format or packaging for the route: the chain of the previous one ends.
    /// </summary>
    FormatChanged = 2,
}
