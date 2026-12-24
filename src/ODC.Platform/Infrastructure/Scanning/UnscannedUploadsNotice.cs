using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// Reminds the operator at every start outside Development that <c>Storage:Antivirus:WhenUnavailable=Accept</c> stores
/// files nobody scanned while the scanner is down.
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class UnscannedUploadsNotice(IOptions<AntivirusOptions> options, IHostEnvironment environment, ILogger<UnscannedUploadsNotice> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment() && options.Value is { IsConfigured: true, WhenUnavailable: UnscannedUploads.Accept })
        {
            LogAccepts();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Logs the reminder.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Storage:Antivirus:WhenUnavailable is Accept: while the malware scanner does not answer, uploads are stored without a scan")]
    private partial void LogAccepts();
}
