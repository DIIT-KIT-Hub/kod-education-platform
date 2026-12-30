using System.Text;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// What the export and the imports of the tests do, and what they were asked for.
/// </summary>
internal sealed class JobScript
{
    /// <summary>
    /// The content of the file the export prepares unless the test says otherwise.
    /// </summary>
    public const string FileText = "the prepared file";

    /// <summary>
    /// Gets or sets how the file is prepared.
    /// </summary>
    public Func<IServiceProvider, CancellationToken, Task<Result<DownloadableFile>>> Export { get; set; } = static (_, _) => Task.FromResult(File());

    /// <summary>
    /// Gets or sets what an import finds: its flag is set when it saves.
    /// </summary>
    public Func<IServiceProvider, bool, CancellationToken, Task<Result<ImportOutcome>>> Import { get; set; } = static (_, applies, _) => Task.FromResult(Outcome(applies));

    /// <summary>
    /// Gets what each run of the export searched for.
    /// </summary>
    public List<string?> Exports { get; } = [];

    /// <summary>
    /// Gets each run of an import: whether it saved, and the content it read.
    /// </summary>
    public List<(bool Applies, string Content)> Imports { get; } = [];

    /// <summary>
    /// Makes a file an export prepares.
    /// </summary>
    /// <param name="text">Its content.</param>
    /// <returns>The file.</returns>
    public static Result<DownloadableFile> File(string text = FileText)
        => new DownloadableFile(new MemoryStream(Encoding.UTF8.GetBytes(text)), "people.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

    /// <summary>
    /// Makes the outcome of an import of two rows.
    /// </summary>
    /// <param name="applied">Whether it was saved.</param>
    /// <param name="problems">The rows that need a correction.</param>
    /// <returns>The outcome.</returns>
    public static Result<ImportOutcome> Outcome(bool applied, params ImportProblem[] problems) => new ImportOutcome(2, 1, 1, 0, applied, problems);
}
