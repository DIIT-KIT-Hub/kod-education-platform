using ODC.Platform.Infrastructure.Files;

namespace ODC.Web.Hosting;

/// <content>
/// The command that copies the stored files between the folder and the object storage.
/// </content>
internal static partial class OperatorCommands
{
    /// <summary>
    /// How many names of files only the target has are printed.
    /// </summary>
    private const int MaxExtraNames = 20;

    /// <summary>
    /// Copies the stored files and reports what the operator does next: the command changes no setting.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="toObjects">Whether to the object storage (else to the folder).</param>
    /// <param name="verify">Whether every copy is read back whole.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 1 when a file was not copied or not verified.</returns>
    private static async Task<int> RunStorageCopyAsync(IServiceProvider services, bool toObjects, bool verify, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var report = await services.GetRequiredService<StorageCopy>().CopyAsync(toObjects, verify, cancellationToken);
        await output.WriteLineAsync($"Copied {report.Copied} files; {report.Present} were there already{(verify ? $"; {report.Verified} read back the same from both" : string.Empty)}.".AsMemory(), cancellationToken);
        if (report.Extra.Count > 0)
        {
            await output.WriteLineAsync($"{report.Extra.Count} files are only in the target (deleted since an earlier copy, or not the cabinet's); nothing was deleted: {string.Join(", ", report.Extra.Take(MaxExtraNames))}{(report.Extra.Count > MaxExtraNames ? ", …" : string.Empty)}".AsMemory(), cancellationToken);
        }

        foreach (var failure in report.Failures)
        {
            await error.WriteLineAsync(failure.AsMemory(), cancellationToken);
        }

        if (report.Failures.Count > 0)
        {
            await error.WriteLineAsync($"{report.Failures.Count} files are not copied: run the command again. Keep Storage:Provider as it is until it succeeds.".AsMemory(), cancellationToken);
            return 1;
        }

        await output.WriteLineAsync($"If a server ran during the copy, stop every server and run the command again. Then set Storage:Provider to {(toObjects ? nameof(StorageProvider.S3) : nameof(StorageProvider.Folder))} for every server and start them.".AsMemory(), cancellationToken);
        return 0;
    }
}
