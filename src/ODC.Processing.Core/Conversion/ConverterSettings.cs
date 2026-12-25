namespace ODC.Processing.Core.Conversion;

/// <summary>
/// How the converter is run.
/// </summary>
/// <param name="Command">The program (LibreOffice's <c>soffice</c>).</param>
/// <param name="WorkFolder">The full path of the folder where each run gets a folder of its own.</param>
/// <param name="TimeLimit">How long a run may take.</param>
/// <param name="MaxResultBytes">The largest result.</param>
public sealed record ConverterSettings(string Command, string WorkFolder, TimeSpan TimeLimit, long MaxResultBytes);
