namespace ODC.Processing.Core.Programs;

/// <summary>
/// One run of a program that opens somebody else's file.
/// </summary>
/// <param name="Command">The program.</param>
/// <param name="Arguments">Its arguments, each given as it is: no shell ever reads them.</param>
/// <param name="Folder">The folder of the run: its home, its temporary files and where it works.</param>
/// <param name="TimeLimit">How long it may take.</param>
public sealed record ProgramCall(string Command, IReadOnlyList<string> Arguments, string Folder, TimeSpan TimeLimit)
{
    /// <summary>
    /// Gets the file it writes, which may not outgrow <see cref="MaxResultBytes"/>.
    /// </summary>
    public string? Result { get; init; }

    /// <summary>
    /// Gets the largest result.
    /// </summary>
    public long MaxResultBytes { get; init; } = long.MaxValue;

    /// <summary>
    /// Gets how many of the last characters it prints are kept (none by default).
    /// </summary>
    public int KeptOutput { get; init; }

    /// <summary>
    /// Gets the variables it gets besides the few every program does.
    /// </summary>
    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();
}
