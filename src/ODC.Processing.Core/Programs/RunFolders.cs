namespace ODC.Processing.Core.Programs;

/// <summary>
/// The folders of the runs: each run gets one of its own, readable by the service's account alone and deleted at once,
/// since it holds somebody's document in the open.
/// </summary>
/// <param name="workFolder">The full path of the folder they are made in.</param>
/// <param name="notDeleted">Told of a folder that could not be deleted.</param>
public sealed class RunFolders(string workFolder, Action<Exception> notDeleted)
{
    /// <summary>
    /// How many times the folder of a run is deleted before it is left to the next start.
    /// </summary>
    private const int DeleteAttempts = 10;

    /// <summary>
    /// How old a folder a stopped server left behind must be to be deleted: a younger one may be another server's.
    /// </summary>
    private static readonly TimeSpan StaleAge = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a refused deletion of a run's folder waits before the next one.
    /// </summary>
    private static readonly TimeSpan DeletePause = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Creates the folder of one run.
    /// </summary>
    /// <returns>The path.</returns>
    public string Create()
    {
        CreatePrivate(workFolder);
        var folder = Path.Combine(workFolder, Guid.CreateVersion7().ToString("N"));
        CreatePrivate(folder);
        return folder;
    }

    /// <summary>
    /// Deletes the folder of a run that has just ended. The system may hold the folder of a program for a moment after it
    /// is gone (Windows, a scanner reading what it wrote), so a refusal is tried again for a couple of seconds: a document
    /// must not lie there until the next start. Never cancelled with the request.
    /// </summary>
    /// <param name="folder">The path to delete.</param>
    /// <returns>A task.</returns>
    public async Task DeleteAsync(string folder)
    {
        for (var attempt = 1; attempt < DeleteAttempts; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Tried again below.
            }

            await Task.Delay(DeletePause, CancellationToken.None);
        }

        Delete(folder);
    }

    /// <summary>
    /// Deletes the folders a process that was stopped during a run left behind.
    /// </summary>
    public void DeleteStale()
    {
        if (!Directory.Exists(workFolder))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(workFolder).Where(static f => DateTime.UtcNow - Directory.GetCreationTimeUtc(f) > StaleAge))
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// Creates a folder only the service's account may read.
    /// </summary>
    /// <param name="path">The folder.</param>
    private static void CreatePrivate(string path)
        => _ = OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(path)
            : Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    /// <summary>
    /// Deletes a folder of a run; one that stays is deleted by the next start.
    /// </summary>
    /// <param name="folder">The path to delete.</param>
    private void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            notDeleted(exception);
        }
    }
}
