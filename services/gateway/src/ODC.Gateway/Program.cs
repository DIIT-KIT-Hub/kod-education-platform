using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using ODC.Gateway.Hosting;
using ODC.Processing.Core.Security;

namespace ODC.Gateway;

/// <summary>
/// The entry point of the notification gateway.
/// </summary>
internal static class Program
{
    /// <summary>
    /// The exit code of a start its settings do not allow, like the cabinet's.
    /// </summary>
    private const int RefusedExitCode = 2;

    /// <summary>
    /// Starts the gateway.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> Main(string[] args)
    {
        // Before the key and the token are read: the memory of this process is written to no file.
        MemoryDumps.Disable(Environment.GetEnvironmentVariable(MemoryDumps.AllowVariable));

        try
        {
            await using var app = GatewayApplication.Build(args);
            await app.RunAsync();
            return 0;
        }
        catch (Exception exception) when (exception is ValidationException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Without its certificates or the token, or with settings it cannot use, it never opens the port.
            await Console.Error.WriteLineAsync($"The notification gateway does not start: {exception.Message}");
            return RefusedExitCode;
        }
    }
}
