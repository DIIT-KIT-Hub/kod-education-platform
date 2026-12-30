namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// What came of a request to the processing service.
/// </summary>
public enum ProcessingResult
{
    /// <summary>
    /// It answered with content, which nobody has checked yet.
    /// </summary>
    Done,

    /// <summary>
    /// The upload is no image of an accepted format, or not as long as it was said to be.
    /// </summary>
    NotAnImage,

    /// <summary>
    /// The image has too many pixels or took too long.
    /// </summary>
    TooComplex,

    /// <summary>
    /// The conversion gave no result.
    /// </summary>
    Failed,

    /// <summary>
    /// The uploaded table is refused; the answer names the reason (<see cref="ProcessingAnswer.Outcome"/>).
    /// </summary>
    Refused,

    /// <summary>
    /// The service has too much to do.
    /// </summary>
    Busy,

    /// <summary>
    /// The service does not answer, not in time, or not as it should.
    /// </summary>
    Unavailable,
}
