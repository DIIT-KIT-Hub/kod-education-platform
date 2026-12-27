namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A date written on a line.
/// </summary>
/// <param name="Day">The day.</param>
/// <param name="Start">Where it begins.</param>
/// <param name="Length">How long it is.</param>
internal sealed record FoundDate(DateOnly Day, int Start, int Length);
