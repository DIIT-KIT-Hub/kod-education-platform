namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The answer of the processing service.
/// </summary>
/// <param name="Result">What came of the request.</param>
/// <param name="Content">The content (<see cref="ProcessingResult.Done"/> only): the caller checks it before anything else is done with it.</param>
public sealed record ProcessingAnswer(ProcessingResult Result, byte[]? Content = null);
