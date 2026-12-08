using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Compares the browser's signing library in <c>wwwroot/lib/eusign</c> with the <see cref="IitManifest.Browser"/> group of
/// the manifest built into this version (review R3-N06/I12): at the start (<see cref="SigningLibraryCheckService"/>, an
/// error in the log) and for the readiness check. Hashing 18 MB on every probe would be wasteful, so the answer is kept
/// while every file keeps its size and time of writing and no file comes or goes.
/// </summary>
/// <param name="environment">The host environment (the web root).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SigningLibraryIntegrity(IWebHostEnvironment environment, ILogger<SigningLibraryIntegrity> logger) : ISigningLibraryIntegrity
{
    /// <summary>
    /// Guards the kept answer.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The files as they were when the kept answer was taken, and the answer.
    /// </summary>
    private (string Stamp, SigningLibraryState State)? _last;

    /// <summary>
    /// Gets the folder of the library.
    /// </summary>
    public string Folder => Path.Combine(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"), "lib", "eusign");

    /// <inheritdoc />
    public SigningLibraryState Check()
    {
        lock (_gate)
        {
            var stamp = StampOf(Folder);
            if (_last is { } last && string.Equals(last.Stamp, stamp, StringComparison.Ordinal))
            {
                return last.State;
            }

            var problems = IitManifest.Shipped.Compare(IitManifest.Browser, Folder);
            var state = new SigningLibraryState(problems.Count == 0, problems);
            if (!state.Intact)
            {
                LogChanged(logger, Folder, string.Join("; ", problems));
            }

            _last = (stamp, state);
            return state;
        }
    }

    /// <summary>
    /// Logs a library that is not the checked release.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="problems">What differs.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The signing library in {Folder} is not the checked release ({Problems}): browsers refuse to sign with it; restore the files of this version")]
    private static partial void LogChanged(ILogger logger, string folder, string problems);

    /// <summary>
    /// The names, sizes and times of writing of the files of a folder, as one text.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The stamp (empty for a missing folder).</returns>
    private static string StampOf(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return string.Empty;
        }

        return string.Join('\n', new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .OrderBy(static f => f.FullName, StringComparer.Ordinal)
            .Select(static f => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"));
    }
}
