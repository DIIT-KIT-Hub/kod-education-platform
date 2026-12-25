namespace ODC.Processing.Core.Protocol;

/// <summary>
/// Why the service gives no result, as it says in the header <see cref="ProcessingHeaders.Outcome"/>.
/// </summary>
public static class ProcessingOutcomes
{
    /// <summary>
    /// The upload is no image of an accepted format (422).
    /// </summary>
    public const string NotAnImage = "not-an-image";

    /// <summary>
    /// The image has too many pixels or took too long (422).
    /// </summary>
    public const string TooComplex = "too-complex";

    /// <summary>
    /// The converter gave no result (422).
    /// </summary>
    public const string Failed = "failed";

    /// <summary>
    /// The lane is full (503 with <c>Retry-After</c>).
    /// </summary>
    public const string Busy = "busy";
}
