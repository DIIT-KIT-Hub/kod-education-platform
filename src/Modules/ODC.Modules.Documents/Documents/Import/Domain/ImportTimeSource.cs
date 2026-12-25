namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// Where the signing time of a signature made outside the cabinet comes from.
/// </summary>
public enum ImportTimeSource
{
    /// <summary>
    /// The signature tells no time.
    /// </summary>
    None = 0,

    /// <summary>
    /// A time-stamp the server verified: the signature existed by then.
    /// </summary>
    TimeStamp = 1,

    /// <summary>
    /// The time the signer's own program wrote into the signature: a claim, no proof.
    /// </summary>
    SignatureAttribute = 2,
}
