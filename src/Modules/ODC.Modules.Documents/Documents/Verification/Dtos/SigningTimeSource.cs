namespace ODC.Modules.Documents.Documents.Verification.Dtos;

/// <summary>
/// Where the signing time kept with a signature came from.
/// </summary>
public enum SigningTimeSource
{
    /// <summary>
    /// The cabinet kept nothing that tells it for certain (an annulled signature without a time-stamp, one the server did
    /// not verify): the time the signature states, or the moment it was received.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// A qualified time-stamp in the signature, verified by the server.
    /// </summary>
    TimeStamp = 1,

    /// <summary>
    /// The signing time the signer's computer wrote into the signature, close to the moment of receipt.
    /// </summary>
    SignatureAttribute = 2,

    /// <summary>
    /// The moment the server received the signature: the signature states none, or an unlikely one.
    /// </summary>
    Receipt = 3,
}
