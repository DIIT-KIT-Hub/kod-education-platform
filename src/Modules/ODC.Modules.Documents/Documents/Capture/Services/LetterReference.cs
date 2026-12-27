namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The document a letter says it answers: "На № 45/01-12 від 10.12.2026". The number and the day are ours, never the letter's.
/// </summary>
/// <param name="Index">The index.</param>
/// <param name="Day">The day.</param>
/// <param name="Line">The line it stands on.</param>
/// <param name="Start">Where the index begins.</param>
/// <param name="Length">How long the index is.</param>
internal sealed record LetterReference(string Index, DateOnly Day, CaptureLine Line, int Start, int Length);
