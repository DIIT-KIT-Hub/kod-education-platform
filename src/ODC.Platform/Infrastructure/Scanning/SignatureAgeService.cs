using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// Asks the malware scanner how old its signatures are: at the start, then every hour, and every five minutes while they are
/// old, unknown or the scanner is silent, so a repair shows soon. A warning is logged once a day; the readiness is degraded
/// all along (<see cref="SignatureAge"/>). In the process that takes the uploads: they rely on these signatures, and its
/// readiness tells of the scanner.
/// </summary>
/// <param name="scanner">The scanner.</param>
/// <param name="age">What is known of the signatures.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SignatureAgeService(
    IFileScanner scanner,
    SignatureAge age,
    IOptions<AntivirusOptions> options,
    TimeProvider time,
    ILogger<SignatureAgeService> logger) : BackgroundService
{
    /// <summary>
    /// How often the scanner is asked.
    /// </summary>
    internal static readonly TimeSpan Period = TimeSpan.FromHours(1);

    /// <summary>
    /// How often it is asked while something is wrong.
    /// </summary>
    internal static readonly TimeSpan PeriodOfTrouble = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How often the same problem is logged.
    /// </summary>
    internal static readonly TimeSpan WarningPeriod = TimeSpan.FromDays(1);

    /// <summary>
    /// The problem last logged.
    /// </summary>
    private SignatureProblem _warned;

    /// <summary>
    /// When it was logged.
    /// </summary>
    private DateTimeOffset _warnedAt;

    /// <summary>
    /// Asks the scanner once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>When to ask again.</returns>
    internal async Task<TimeSpan> CheckAsync(CancellationToken cancellationToken)
    {
        var version = await scanner.FindVersionAsync(cancellationToken);
        if (version is not null)
        {
            age.Record(version);
        }

        var problem = age.Problem;
        Warn(problem);
        return version is null || problem != SignatureProblem.None ? PeriodOfTrouble : Period;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (age.IsWatched)
        {
            await Task.Delay(await CheckAsync(stoppingToken), time, stoppingToken);
        }
    }

    /// <summary>
    /// Logs a problem, the same one once a day.
    /// </summary>
    /// <param name="problem">The problem.</param>
    private void Warn(SignatureProblem problem)
    {
        var now = time.GetUtcNow();
        if (problem == _warned && (problem == SignatureProblem.None || now - _warnedAt < WarningPeriod))
        {
            return;
        }

        _warned = problem;
        _warnedAt = now;
        if (problem == SignatureProblem.Old)
        {
            LogOld(options.Value.MaxSignatureAgeDays, age.Reply);
        }
        else if (problem == SignatureProblem.Unknown)
        {
            LogUnknown(age.Reply);
        }
    }

    /// <summary>
    /// Logs signatures that are too old.
    /// </summary>
    /// <param name="days">The most days they may have.</param>
    /// <param name="reply">The answer of the scanner.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The signatures of the malware scanner are older than {Days} days ({Reply}): new malware passes the scan. Uploads are still scanned and taken; check freshclam")]
    private partial void LogOld(int days, string reply);

    /// <summary>
    /// Logs signatures of an unknown age.
    /// </summary>
    /// <param name="reply">The answer of the scanner.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The malware scanner does not tell when its signatures were built ({Reply}), so their age is unknown. Uploads are still scanned and taken")]
    private partial void LogUnknown(string reply);
}
