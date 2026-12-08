using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Checks the browser's signing library against the manifest once at the start (<see cref="SigningLibraryIntegrity"/>
/// logs an error when it differs), in the background so the start does not wait for hashing the files.
/// </summary>
/// <param name="integrity">The check.</param>
internal sealed class SigningLibraryCheckService(ISigningLibraryIntegrity integrity) : BackgroundService
{
    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(integrity.Check, stoppingToken);
}
