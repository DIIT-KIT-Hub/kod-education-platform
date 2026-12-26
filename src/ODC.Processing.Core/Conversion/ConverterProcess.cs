using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ODC.Processing.Core.Conversion;

/// <summary>
/// Runs LibreOffice without a window for one file: with a profile and a folder of its own, deleted at once, a bare
/// environment, a time limit and a limit of what it writes. The folders hold documents in the open for as long as a
/// conversion takes, so only the service's account may read them. What it wrote is nobody's PDF yet: the caller checks it.
/// The program is told to read the file as a .docx and nothing else (<see cref="DocxFilter"/>): left to itself it tells the
/// format by the content and would open a text, a page of HTML or a document of any older format under that name, with
/// every reader it has. What does not even begin as an archive is not given to it at all.
/// </summary>
/// <param name="settings">How it is run.</param>
/// <param name="notDeleted">Told of a folder of a run that could not be deleted.</param>
public sealed class ConverterProcess(ConverterSettings settings, Action<Exception> notDeleted)
{
    /// <summary>
    /// How much of what the program says of an error is logged.
    /// </summary>
    private const int MessageLength = 500;

    /// <summary>
    /// How many times the folder of a run is deleted before it is left to the next start.
    /// </summary>
    private const int DeleteAttempts = 10;

    /// <summary>
    /// LibreOffice's name of its reader of .docx files (Office Open XML), the only one a conversion may use.
    /// </summary>
    private const string DocxFilter = "MS Word 2007 XML";

    /// <summary>
    /// How old a folder a stopped server left behind must be to be deleted: a younger one may be another server's.
    /// </summary>
    private static readonly TimeSpan StaleAge = TimeSpan.FromHours(1);

    /// <summary>
    /// How often the size of the result is looked at.
    /// </summary>
    private static readonly TimeSpan WatchPeriod = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long a refused deletion of a run's folder waits before the next one.
    /// </summary>
    private static readonly TimeSpan DeletePause = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// The only variables of the server's environment the program gets: the others may hold secrets.
    /// </summary>
    private static readonly string[] Inherited = ["PATH", "SystemRoot", "LANG", "LC_ALL"];

    /// <summary>
    /// Gets how a .docx file begins: the header of the first entry of its archive.
    /// </summary>
    private static ReadOnlySpan<byte> ArchiveStart => [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// Makes a PDF of a .docx file.
    /// </summary>
    /// <param name="docx">The file, at its start (owned by the caller).</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>How it ended, with the file it wrote.</returns>
    public async Task<ConversionOutcome> ToPdfAsync(Stream docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        var folder = CreateFolder();
        try
        {
            var input = Path.Combine(folder, "document.docx");
            var output = Path.Combine(folder, "out");
            await using (var file = new FileStream(input, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                await docx.CopyToAsync(file, cancellationToken);
                if (!await IsArchiveAsync(file, cancellationToken))
                {
                    return new ConversionOutcome(ConversionVerdict.NoResult);
                }
            }

            _ = Directory.CreateDirectory(output);
            var result = Path.Combine(output, "document.pdf");
            string[] arguments =
            [
                ProfileOf(folder),
                "--headless",
                "--invisible",
                "--nologo",
                "--nodefault",
                "--nofirststartwizard",
                "--nolockcheck",
                "--norestore",
                $"--infilter={DocxFilter}",
                "--convert-to",
                "pdf:writer_pdf_Export",
                "--outdir",
                output,
                input,
            ];
            var outcome = await RunAsync(arguments, folder, result, cancellationToken);
            if (outcome.Verdict != ConversionVerdict.Done)
            {
                return outcome;
            }

            var written = new FileInfo(result);
            return written.Exists && written.Length > 0 && written.Length <= settings.MaxResultBytes
                ? outcome with { Result = await File.ReadAllBytesAsync(result, cancellationToken) }
                : new ConversionOutcome(ConversionVerdict.NoResult);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return new ConversionOutcome(ConversionVerdict.NotRun, Cause: exception);
        }
        finally
        {
            await DeleteRunAsync(folder);
        }
    }

    /// <summary>
    /// Asks the program for its version, so a wrong path is seen at the start and not by the first author.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended (<see cref="ConversionVerdict.Done"/>: it answered).</returns>
    public async Task<ConversionOutcome> ProbeAsync(CancellationToken cancellationToken)
    {
        string? folder = null;
        try
        {
            folder = CreateFolder();
            return await RunAsync([ProfileOf(folder), "--headless", "--version"], folder, null, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return new ConversionOutcome(ConversionVerdict.NotRun, Cause: exception);
        }
        finally
        {
            if (folder is not null)
            {
                await DeleteRunAsync(folder);
            }
        }
    }

    /// <summary>
    /// Deletes the folders a process that was stopped during a conversion left behind.
    /// </summary>
    public void DeleteStale()
    {
        if (!Directory.Exists(settings.WorkFolder))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(settings.WorkFolder).Where(static f => DateTime.UtcNow - Directory.GetCreationTimeUtc(f) > StaleAge))
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// Whether a written file begins as an archive does.
    /// </summary>
    /// <param name="file">The file, readable.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    private static async Task<bool> IsArchiveAsync(FileStream file, CancellationToken cancellationToken)
    {
        var start = new byte[ArchiveStart.Length];
        file.Position = 0;
        var read = await file.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        return read == start.Length && start.AsSpan().SequenceEqual(ArchiveStart);
    }

    /// <summary>
    /// The profile of one run, so nothing of another document or person is in it.
    /// </summary>
    /// <param name="folder">The folder of the run.</param>
    /// <returns>The argument.</returns>
    private static string ProfileOf(string folder) => $"-env:UserInstallation={new Uri(Path.Combine(folder, "profile")).AbsoluteUri}";

    /// <summary>
    /// Creates a folder only the service's account may read.
    /// </summary>
    /// <param name="path">The folder.</param>
    private static void CreatePrivate(string path)
        => _ = OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(path)
            : Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    /// <summary>
    /// Ends the program with everything it started.
    /// </summary>
    /// <param name="process">The program.</param>
    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);

            // Its files can be deleted only once it is gone.
            _ = process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // It ended by itself meanwhile.
        }
    }

    /// <summary>
    /// Creates the folder of one run.
    /// </summary>
    /// <returns>The path.</returns>
    private string CreateFolder()
    {
        CreatePrivate(settings.WorkFolder);
        var folder = Path.Combine(settings.WorkFolder, Guid.CreateVersion7().ToString("N"));
        CreatePrivate(folder);
        return folder;
    }

    /// <summary>
    /// Runs the program within its time.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="folder">The folder of the run: its home, its temporary files and where it works.</param>
    /// <param name="result">The file it writes, which may not outgrow its limit.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>How it ended; the result itself is not read.</returns>
    private async Task<ConversionOutcome> RunAsync(string[] arguments, string folder, string? result, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(settings.Command)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var name in Inherited)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }

        foreach (var name in (string[])["HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TMPDIR", "TEMP", "TMP"])
        {
            start.Environment[name] = folder;
        }

        using var process = new Process { StartInfo = start };
        var message = new StringBuilder();
        process.OutputDataReceived += static (_, _) => { };
        process.ErrorDataReceived += (sender, line) =>
        {
            lock (message)
            {
                if (line.Data is { } text && message.Length < MessageLength)
                {
                    _ = message.Append(text).Append(' ');
                }
            }
        };
        _ = process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(settings.TimeLimit);
        try
        {
            var ended = process.WaitForExitAsync(limit.Token);
            while (await Task.WhenAny(ended, Task.Delay(WatchPeriod, limit.Token)) != ended)
            {
                limit.Token.ThrowIfCancellationRequested();
                if (result is not null && new FileInfo(result) is { Exists: true } written && written.Length > settings.MaxResultBytes)
                {
                    return new ConversionOutcome(ConversionVerdict.TooLarge);
                }
            }

            await ended;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ConversionOutcome(ConversionVerdict.TimedOut);
        }
        finally
        {
            Kill(process);
        }

        if (process.ExitCode == 0)
        {
            return new ConversionOutcome(ConversionVerdict.Done);
        }

        string said;
        lock (message)
        {
            said = message.ToString();
        }

        return new ConversionOutcome(ConversionVerdict.EndedWithError, ExitCode: process.ExitCode, Said: said);
    }

    /// <summary>
    /// Deletes the folder of a run that has just ended. The system may hold the folder of a program for a moment after it
    /// is gone (Windows, a scanner reading what it wrote), so a refusal is tried again for a couple of seconds: a document
    /// must not lie there until the next start. Never cancelled with the request.
    /// </summary>
    /// <param name="folder">The path to delete.</param>
    /// <returns>A task.</returns>
    private async Task DeleteRunAsync(string folder)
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
