using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using ODC.Processing.Core.Security;
using ODC.Processing.Hosting;

namespace ODC.Processing;

/// <summary>
/// The entry point of the processing service.
/// </summary>
internal static class Program
{
    /// <summary>
    /// The exit code of a start its settings do not allow, like the cabinet's.
    /// </summary>
    private const int RefusedExitCode = 2;

    /// <summary>
    /// Starts the service.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> Main(string[] args)
    {
        // Before the key is read: the memory of this process, with the files of people under way, is written to no file
        // (security test of 2026-12-28, W4A-02).
        MemoryDumps.Disable(Environment.GetEnvironmentVariable(MemoryDumps.AllowVariable));

        try
        {
            await using var app = ProcessingApplication.Build(args);
            await app.RunAsync();
            return 0;
        }
        catch (Exception exception) when (exception is ValidationException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Without its certificates, or with settings it cannot use, it never opens the port.
            await Console.Error.WriteLineAsync($"The processing service does not start: {exception.Message}");
            return RefusedExitCode;
        }
    }
}
