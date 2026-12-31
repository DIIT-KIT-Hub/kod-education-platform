using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using ODC.Processing.Core.Conversion;

namespace ODC.Processing.Core.Programs;

/// <summary>
/// Runs a program that opens somebody else's file: without a shell or a window, with a bare environment, a home of its
/// own, a time limit and a limit of what it writes; whatever it started ends with it.
/// </summary>
public static class ProgramRunner
{
    /// <summary>
    /// How much of what the program says of an error is kept.
    /// </summary>
    private const int MessageLength = 500;

    /// <summary>
    /// How much of what a program writes is read at once.
    /// </summary>
    private const int BlockLength = 8 * 1024;

    /// <summary>
    /// How often the size of the result is looked at.
    /// </summary>
    private static readonly TimeSpan WatchPeriod = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The only variables of the server's environment the program gets: the others may hold secrets.
    /// </summary>
    private static readonly string[] Inherited = ["PATH", "SystemRoot", "LANG", "LC_ALL"];

    /// <summary>
    /// Runs a program within its time.
    /// </summary>
    /// <param name="call">The program and its limits.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>How it ended; the result itself is not read.</returns>
    /// <exception cref="Win32Exception">It could not be started.</exception>
    public static async Task<ConversionOutcome> RunAsync(ProgramCall call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        using var process = new Process { StartInfo = StartOf(call) };
        _ = process.Start();
        process.StandardInput.Close();
        var output = KeepLastAsync(process.StandardOutput, call.KeptOutput);
        var message = KeepFirstAsync(process.StandardError);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(call.TimeLimit);
        try
        {
            var ended = process.WaitForExitAsync(limit.Token);
            while (await Task.WhenAny(ended, Task.Delay(WatchPeriod, limit.Token)) != ended)
            {
                limit.Token.ThrowIfCancellationRequested();
                if (call.Result is not null && new FileInfo(call.Result) is { Exists: true } written && written.Length > call.MaxResultBytes)
                {
                    return new ConversionOutcome(ConversionVerdict.TooLarge);
                }
            }

            await ended;

            // A process the program left behind keeps the pipes open: the end of the output counts to the time too (review R4-F02).
            _ = await Task.WhenAll(output, message).WaitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ConversionOutcome(ConversionVerdict.TimedOut);
        }
        finally
        {
            Kill(process);
        }

        return process.ExitCode == 0
            ? new ConversionOutcome(ConversionVerdict.Done, Output: await output)
            : new ConversionOutcome(ConversionVerdict.EndedWithError, ExitCode: process.ExitCode, Said: await message);
    }

    /// <summary>
    /// Describes the start of a program.
    /// </summary>
    /// <param name="call">The program.</param>
    /// <returns>The description.</returns>
    private static ProcessStartInfo StartOf(ProgramCall call)
    {
        var start = new ProcessStartInfo(call.Command)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = call.Folder,
        };
        foreach (var argument in call.Arguments)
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
            start.Environment[name] = call.Folder;
        }

        foreach (var (name, value) in call.Variables)
        {
            start.Environment[name] = value;
        }

        return start;
    }

    /// <summary>
    /// Reads all a program prints and keeps the end of it: what it says itself stands after what it repeats of the file.
    /// Read by lines, the title of a PDF without a line break took a gigabyte (review R8-E06).
    /// </summary>
    /// <param name="stream">What it prints.</param>
    /// <param name="most">The most characters kept.</param>
    /// <returns>The end of the text, with its line breaks as <c>\n</c>.</returns>
    private static async Task<string> KeepLastAsync(StreamReader stream, int most)
    {
        var block = new char[BlockLength];
        var kept = new StringBuilder();
        int read;
        while ((read = await ReadAsync(stream, block)) > 0)
        {
            if (most == 0)
            {
                continue;
            }

            _ = kept.Append(block, 0, read);
            if (kept.Length > most)
            {
                _ = kept.Remove(0, kept.Length - most);
            }
        }

        return kept.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>
    /// Reads all a program says of an error and keeps its beginning, in one line.
    /// </summary>
    /// <param name="stream">What it says.</param>
    /// <returns>The beginning.</returns>
    private static async Task<string> KeepFirstAsync(StreamReader stream)
    {
        var block = new char[BlockLength];
        var kept = new StringBuilder();
        int read;
        while ((read = await ReadAsync(stream, block)) > 0)
        {
            _ = kept.Append(block, 0, Math.Min(read, MessageLength - kept.Length));
        }

        return kept.ToString().ReplaceLineEndings(" ");
    }

    /// <summary>
    /// Reads a block of what a program writes.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="block">Where to.</param>
    /// <returns>How many characters; none at the end or once the program was ended.</returns>
    private static async Task<int> ReadAsync(StreamReader stream, char[] block)
    {
        try
        {
            return await stream.ReadAsync(block.AsMemory());
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
            return 0;
        }
    }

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
}
