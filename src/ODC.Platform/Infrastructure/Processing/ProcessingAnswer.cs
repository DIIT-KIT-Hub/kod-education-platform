namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The answer of the processing service.
/// </summary>
/// <param name="Result">What came of the request.</param>
/// <param name="Content">The content (<see cref="ProcessingResult.Done"/> only): the caller checks it before anything else is done with it.</param>
public sealed record ProcessingAnswer(ProcessingResult Result, byte[]? Content = null)
{
    /// <summary>
    /// Gets the reason the service names (<see cref="ProcessingResult.Refused"/> only).
    /// </summary>
    public string? Outcome { get; init; }

    /// <summary>
    /// Gets the cell the service names with the reason, as it came: the caller checks it.
    /// </summary>
    public string? Cell { get; init; }

    /// <summary>
    /// Gets a value indicating whether the service had the whole file when it went silent, broke off or failed
    /// (<see cref="ProcessingResult.Unavailable"/> only): the file itself may be why. One that was never reached is no
    /// fault of a file.
    /// </summary>
    public bool IsBroken { get; init; }
}
