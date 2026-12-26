using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// How old the signatures of the malware scanner are, by its last answer (<see cref="SignatureAgeService"/> asks). Old
/// signatures let new malware through, so the readiness and the log tell of them; no upload is ever refused for it.
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
public sealed class SignatureAge(IOptions<AntivirusOptions> options, TimeProvider time)
{
    /// <summary>
    /// How far ahead of the clock a date may be: the time zone of the daemon, and clocks that differ.
    /// </summary>
    private static readonly TimeSpan Ahead = TimeSpan.FromDays(1);

    /// <summary>
    /// The last answer.
    /// </summary>
    private volatile ScannerVersion? _version;

    /// <summary>
    /// Gets a value indicating whether the age is watched at all.
    /// </summary>
    public bool IsWatched => options.Value is { IsConfigured: true, MaxSignatureAgeDays: > 0 };

    /// <summary>
    /// Gets what is wrong with the signatures now. Unknown is not old: an answer without a date says so. A scanner that has
    /// not been asked yet, or never answered, has no problem here (that it is silent the readiness tells by itself).
    /// </summary>
    public SignatureProblem Problem
    {
        get
        {
            if (!IsWatched || _version is not { } version)
            {
                return SignatureProblem.None;
            }

            var now = time.GetUtcNow();
            if (version.SignaturesBuiltAt is not { } builtAt || builtAt > now + Ahead)
            {
                return SignatureProblem.Unknown;
            }

            return now - builtAt > TimeSpan.FromDays(options.Value.MaxSignatureAgeDays) ? SignatureProblem.Old : SignatureProblem.None;
        }
    }

    /// <summary>
    /// Gets the last answer of the scanner, for the log.
    /// </summary>
    public string Reply => _version?.Reply ?? string.Empty;

    /// <summary>
    /// Remembers an answer of the scanner.
    /// </summary>
    /// <param name="version">The answer.</param>
    public void Record(ScannerVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        _version = version;
    }
}
