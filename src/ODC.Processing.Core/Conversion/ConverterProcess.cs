using System.ComponentModel;
using ODC.Processing.Core.Programs;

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
    /// LibreOffice's name of its reader of .docx files (Office Open XML), the only one a conversion may use.
    /// </summary>
    private const string DocxFilter = "MS Word 2007 XML";

    /// <summary>
    /// The folders of the runs.
    /// </summary>
    private readonly RunFolders _folders = new(settings.WorkFolder, notDeleted);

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
        var folder = _folders.Create();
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
            await _folders.DeleteAsync(folder);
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
            folder = _folders.Create();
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
                await _folders.DeleteAsync(folder);
            }
        }
    }

    /// <summary>
    /// Deletes the folders a process that was stopped during a conversion left behind.
    /// </summary>
    public void DeleteStale() => _folders.DeleteStale();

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
    /// Runs the program within its time.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="folder">The folder of the run.</param>
    /// <param name="result">The file it writes, which may not outgrow its limit.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>How it ended; the result itself is not read.</returns>
    private Task<ConversionOutcome> RunAsync(string[] arguments, string folder, string? result, CancellationToken cancellationToken)
        => ProgramRunner.RunAsync(new ProgramCall(settings.Command, arguments, folder, settings.TimeLimit) { Result = result, MaxResultBytes = settings.MaxResultBytes }, cancellationToken);
}
