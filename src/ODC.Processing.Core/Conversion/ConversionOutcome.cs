namespace ODC.Processing.Core.Conversion;

/// <summary>
/// How a run of the converter ended, for the caller's answer and its log.
/// </summary>
/// <param name="Verdict">How it ended.</param>
/// <param name="Result">The file it wrote (<see cref="ConversionVerdict.Done"/> only, and only of a conversion). Nobody has checked it.</param>
/// <param name="ExitCode">Its exit code (<see cref="ConversionVerdict.EndedWithError"/> only).</param>
/// <param name="Said">The beginning of what it wrote on its error stream.</param>
/// <param name="Cause">Why it could not be run.</param>
/// <param name="Output">What it printed, when that was asked for (<see cref="ConversionVerdict.Done"/> only).</param>
public sealed record ConversionOutcome(ConversionVerdict Verdict, byte[]? Result = null, int ExitCode = 0, string Said = "", Exception? Cause = null, string Output = "");
