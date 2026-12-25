using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Runs LibreOffice without a window for one file: with a profile and a folder of its own, deleted at once, a bare
/// environment, a time limit and a limit of what it writes. Its result is a PDF only when the server's own strict reader
/// reads it. The folders hold documents in the open for as long as a conversion takes, so only the service may read them.
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="environment">Where the application lives.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LibreOfficeConverter(IOptions<ConversionOptions> options, IHostEnvironment environment, ILogger<LibreOfficeConverter> logger) : IDocumentConverter
{
    /// <summary>
    /// The error code of a failed conversion.
    /// </summary>
    public const string FailedCode = "conversion_failed";

    /// <summary>
    /// How much of what the program says of an error is logged.
    /// </summary>
    private const int MessageLength = 500;

    /// <summary>
    /// How many times the folder of a run is deleted before it is left to the next start.
    /// </summary>
    private const int DeleteAttempts = 10;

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

    /// <inheritdoc />
    public bool IsConfigured => options.Value.IsConfigured;

    /// <inheritdoc />
    public async Task<Result<byte[]>> ToPdfAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        var folder = CreateFolder();
        try
        {
            var input = Path.Combine(folder, "document.docx");
            var output = Path.Combine(folder, "out");
            await File.WriteAllBytesAsync(input, docx, cancellationToken);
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
                "--convert-to",
                "pdf:writer_pdf_Export",
                "--outdir",
                output,
                input,
            ];
            if (!await RunAsync(arguments, folder, result, cancellationToken))
            {
                return Failed();
            }

            var pdf = new FileInfo(result);
            if (!pdf.Exists || pdf.Length is 0 or > DocumentFileRules.MaxDocumentSize)
            {
                LogNoResult(logger);
                return Failed();
            }

            var content = await File.ReadAllBytesAsync(result, cancellationToken);
            if (IsReadable(content))
            {
                return content;
            }

            LogUnreadableResult(logger);
            return Failed();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            LogFailed(logger, exception);
            return Failed();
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
    /// <returns>Whether it answered.</returns>
    public async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        string? folder = null;
        try
        {
            folder = CreateFolder();
            return await RunAsync([ProfileOf(folder), "--headless", "--version"], folder, null, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            LogFailed(logger, exception);
            return false;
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
    /// Deletes the folders a server that was stopped during a conversion left behind.
    /// </summary>
    public void DeleteStale()
    {
        var root = Root();
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(root).Where(static f => DateTime.UtcNow - Directory.GetCreationTimeUtc(f) > StaleAge))
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// The failure an author sees: the cause is in the log, since only the operator can do something about it.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Failed()
        => new(FailedCode, Texts.T("Сервер не зміг перетворити документ на PDF. Спробуйте ще раз, а якщо помилка повториться, зверніться до адміністратора."), ErrorType.Unavailable);

    /// <summary>
    /// The profile of one run, so nothing of another document or person is in it.
    /// </summary>
    /// <param name="folder">The folder of the run.</param>
    /// <returns>The argument.</returns>
    private static string ProfileOf(string folder) => $"-env:UserInstallation={new Uri(Path.Combine(folder, "profile")).AbsoluteUri}";

    /// <summary>
    /// Whether the strict reader, which the signatures of a PDF are checked with, reads a file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsReadable(byte[] pdf)
    {
        if (!pdf.AsSpan().StartsWith("%PDF-"u8))
        {
            return false;
        }

        try
        {
            PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).CheckObjects();
            return true;
        }
        catch (PdfStructureException)
        {
            return false;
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
    /// Logs a program that could not be run.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents (Documents:Conversion:Command) could not be run")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a program that ended with an error.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="said">What it wrote on its error stream.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents ended with code {ExitCode}: {Said}")]
    private static partial void LogExit(ILogger logger, int exitCode, string said);

    /// <summary>
    /// Logs a program ended for its time.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="seconds">The limit.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents did not end within {Seconds} s and was stopped")]
    private static partial void LogTimeout(ILogger logger, int seconds);

    /// <summary>
    /// Logs a program ended for the size of its result.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents wrote more than a document's file may take and was stopped")]
    private static partial void LogTooLarge(ILogger logger);

    /// <summary>
    /// Logs a run without a result.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents ended without a PDF of an acceptable size")]
    private static partial void LogNoResult(ILogger logger);

    /// <summary>
    /// Logs a result the strict reader refuses.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The converter of documents wrote a file the server does not read as a PDF")]
    private static partial void LogUnreadableResult(ILogger logger);

    /// <summary>
    /// Logs a folder that stayed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A folder of a conversion could not be deleted")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception);

    /// <summary>
    /// The folder of the conversions.
    /// </summary>
    /// <returns>The full path.</returns>
    private string Root() => Path.GetFullPath(options.Value.WorkFolder, environment.ContentRootPath);

    /// <summary>
    /// Creates the folder of one run.
    /// </summary>
    /// <returns>The path.</returns>
    private string CreateFolder()
    {
        var root = Root();
        CreatePrivate(root);
        var folder = Path.Combine(root, Guid.CreateVersion7().ToString("N"));
        CreatePrivate(folder);
        return folder;
    }

    /// <summary>
    /// Runs the program within its time.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="folder">The folder of the run: its home, its temporary files and where it works.</param>
    /// <param name="result">The file it writes, which may not outgrow a document's file.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>Whether it ended well.</returns>
    private async Task<bool> RunAsync(string[] arguments, string folder, string? result, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(options.Value.Command)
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
        limit.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        try
        {
            var ended = process.WaitForExitAsync(limit.Token);
            while (await Task.WhenAny(ended, Task.Delay(WatchPeriod, limit.Token)) != ended)
            {
                limit.Token.ThrowIfCancellationRequested();
                if (result is not null && new FileInfo(result) is { Exists: true, Length: > DocumentFileRules.MaxDocumentSize })
                {
                    LogTooLarge(logger);
                    return false;
                }
            }

            await ended;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimeout(logger, options.Value.TimeoutSeconds);
            return false;
        }
        finally
        {
            Kill(process);
        }

        if (process.ExitCode == 0)
        {
            return true;
        }

        string said;
        lock (message)
        {
            said = message.ToString();
        }

        LogExit(logger, process.ExitCode, said);
        return false;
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
            LogNotDeleted(logger, exception);
        }
    }
}
