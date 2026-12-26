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
        var output = new StringBuilder();
        var message = new StringBuilder();
        process.OutputDataReceived += (_, line) => Keep(output, line.Data, '\n', call.KeptOutput);
        process.ErrorDataReceived += (_, line) => Keep(message, line.Data, ' ', MessageLength);
        _ = process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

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
            ? new ConversionOutcome(ConversionVerdict.Done, Output: TextOf(output))
            : new ConversionOutcome(ConversionVerdict.EndedWithError, ExitCode: process.ExitCode, Said: TextOf(message));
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
    /// Keeps a line of what a program writes while there is room.
    /// </summary>
    /// <param name="kept">What is kept.</param>
    /// <param name="line">The line, or <see langword="null"/> at the end.</param>
    /// <param name="separator">What stands after it.</param>
    /// <param name="most">The most characters.</param>
    private static void Keep(StringBuilder kept, string? line, char separator, int most)
    {
        lock (kept)
        {
            if (line is not null && kept.Length < most)
            {
                _ = kept.Append(line.AsSpan(0, Math.Min(line.Length, most - kept.Length))).Append(separator);
            }
        }
    }

    /// <summary>
    /// Reads what was kept.
    /// </summary>
    /// <param name="kept">What was kept.</param>
    /// <returns>The text.</returns>
    private static string TextOf(StringBuilder kept)
    {
        lock (kept)
        {
            return kept.ToString();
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
