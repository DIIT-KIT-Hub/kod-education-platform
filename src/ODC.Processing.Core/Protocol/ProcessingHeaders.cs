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
    /// How many pages of a scan are enough: a whole number from 1, less than the service's own limit to matter. It may be left
    /// out, and a service of an earlier version reads the scan as if it were.
    /// </summary>
    public const string MaxPages = "ODC-Max-Pages";

    /// <summary>
    /// The page of a scan to begin with: a whole number from 1, which is what leaving it out means. A long scan is read in
    /// several requests, each going on where the answer before it says (<see cref="RecognizedText.NextPage"/>).
    /// </summary>
    public const string FirstPage = "ODC-First-Page";

    /// <summary>
    /// How an uploaded table is written (<see cref="TableRequest.KindOf"/>).
    /// </summary>
    public const string TableKind = "ODC-Table-Kind";

    /// <summary>
    /// The most rows and columns of a table the cabinet takes (<see cref="TableRequest.Format"/>): <c>10001,100</c>.
    /// </summary>
    public const string TableSize = "ODC-Table-Size";

    /// <summary>
    /// The address of the cell a table is refused for (<c>B12</c>).
    /// </summary>
    public const string Cell = "ODC-Cell";

    /// <summary>
    /// Why the service gives no result (<see cref="ProcessingOutcomes"/>).
    /// </summary>
    public const string Outcome = "ODC-Outcome";

    /// <summary>
    /// The trace of the cabinet's request (32 hexadecimal digits), for the log of the service.
    /// </summary>
    public const string TraceId = "ODC-Trace-Id";
}
