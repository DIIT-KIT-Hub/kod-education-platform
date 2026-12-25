namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The headers of the protocol of the processing service. What describes an upload travels in headers, never in the
/// address, so no log of addresses keeps it.
/// </summary>
public static class ProcessingHeaders
{
    /// <summary>
    /// What an image is encoded for (<see cref="ImageRequest.NameOf"/>).
    /// </summary>
    public const string ImageKind = "ODC-Image-Kind";

    /// <summary>
    /// The part of an image to keep (<see cref="ImageRequest.Format"/>); left out for all of it.
    /// </summary>
    public const string ImageArea = "ODC-Image-Area";

    /// <summary>
    /// Why the service gives no result (<see cref="ProcessingOutcomes"/>).
    /// </summary>
    public const string Outcome = "ODC-Outcome";

    /// <summary>
    /// The trace of the cabinet's request (32 hexadecimal digits), for the log of the service.
    /// </summary>
    public const string TraceId = "ODC-Trace-Id";
}
