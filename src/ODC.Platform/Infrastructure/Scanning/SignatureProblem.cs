namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// What is wrong with the signatures of the malware scanner (<see cref="SignatureAge"/>).
/// </summary>
public enum SignatureProblem
{
    /// <summary>
    /// Nothing is known to be wrong.
    /// </summary>
    None,

    /// <summary>
    /// They are older than <c>Storage:Antivirus:MaxSignatureAgeDays</c>.
    /// </summary>
    Old,

    /// <summary>
    /// The scanner answers, but not when its signatures were built.
    /// </summary>
    Unknown,
}
