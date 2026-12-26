namespace ODC.Processing.Core.Protocol;

/// <summary>
/// Why the service gives no result, as it says in the header <see cref="ProcessingHeaders.Outcome"/>.
/// </summary>
public static class ProcessingOutcomes
{
    /// <summary>
    /// The upload is no image of an accepted format, or no readable PDF where one may be sent (422).
    /// </summary>
    public const string NotAnImage = "not-an-image";

    /// <summary>
    /// The image has too many pixels, or the upload took too long (422).
    /// </summary>
    public const string TooComplex = "too-complex";

    /// <summary>
    /// The program gave no result (422).
    /// </summary>
    public const string Failed = "failed";

    /// <summary>
    /// The lane is full, or the program is not ready (503 with <c>Retry-After</c>): the same upload may be sent later.
    /// </summary>
    public const string Busy = "busy";
}
