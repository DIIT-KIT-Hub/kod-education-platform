namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// Where the signing time of a conclusion is from, by the names of the protocol.
/// </summary>
public enum EuropeanTimeSource
{
    /// <summary>The signature holds no time.</summary>
    None = 0,

    /// <summary>The signer's computer wrote it.</summary>
    Claimed = 1,

    /// <summary>A time-stamp the tool accepted.</summary>
    TimeStamp = 2,
}
