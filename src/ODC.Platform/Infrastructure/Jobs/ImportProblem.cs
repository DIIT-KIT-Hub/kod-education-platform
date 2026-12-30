namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Something wrong in an imported file.
/// </summary>
/// <param name="Row">The number of the row as a spreadsheet program shows it, or <see langword="null"/> for the whole file.</param>
/// <param name="Subject">Whom or what the row names (an address, a name), or <see langword="null"/>.</param>
/// <param name="Message">What is wrong and what to do, in the language of the person.</param>
public sealed record ImportProblem(int? Row, string? Subject, string Message);
