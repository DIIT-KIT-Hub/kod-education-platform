using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Composition.Services;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// Writes a small script that stands for the program that converts documents: it is called with the arguments of the real
/// one and writes what the test gave it as the result.
/// </summary>
internal static class FakeConverter
{
    /// <summary>
    /// Writes a script.
    /// </summary>
    /// <param name="folder">Where to write it.</param>
    /// <param name="result">What it writes as the PDF, or null for nothing.</param>
    /// <param name="exitCode">The code it ends with.</param>
    /// <param name="hangs">Whether it goes on for half a minute first.</param>
    /// <returns>The command.</returns>
    public static string Write(string folder, byte[]? result, int exitCode = 0, bool hangs = false)
    {
        var sample = Path.Combine(folder, "result.bin");
        if (result is not null)
        {
            File.WriteAllBytes(sample, result);
        }

        if (OperatingSystem.IsWindows())
        {
            var batch = Path.Combine(folder, "convert.cmd");
            string[] lines =
            [
                "@echo off",
                hangs ? "ping -n 30 127.0.0.1 >nul" : "rem at once",
                ":next",
                "if \"%~1\"==\"\" goto done",
                result is null ? "rem nothing" : $"if \"%~1\"==\"--outdir\" copy /b \"{sample}\" \"%~2\\document.pdf\" >nul",
                "shift",
                "goto next",
                ":done",
                $"exit /b {exitCode}",
            ];
            File.WriteAllText(batch, string.Join("\r\n", lines), Encoding.ASCII);
            return batch;
        }

        var script = Path.Combine(folder, "convert.sh");
        string[] commands =
        [
            "#!/bin/sh",
            hangs ? "sleep 30" : ":",
            "while [ $# -gt 0 ]; do",
            result is null ? ":" : $"if [ \"$1\" = \"--outdir\" ]; then cp \"{sample}\" \"$2/document.pdf\"; fi",
            "shift",
            "done",
            $"exit {exitCode}",
        ];
        File.WriteAllText(script, string.Join('\n', commands), Encoding.ASCII);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }

    /// <summary>
    /// The converter with a command.
    /// </summary>
    /// <param name="folder">The content root of the test.</param>
    /// <param name="command">The command.</param>
    /// <param name="timeoutSeconds">How long it may take.</param>
    /// <returns>The converter.</returns>
    public static LibreOfficeConverter Create(TemporaryFolder folder, string command, int timeoutSeconds = 30)
        => new(
            Options.Create(new ConversionOptions { Command = command, WorkFolder = "work", TimeoutSeconds = timeoutSeconds }),
            folder.Environment,
            NullLogger<LibreOfficeConverter>.Instance);
}
