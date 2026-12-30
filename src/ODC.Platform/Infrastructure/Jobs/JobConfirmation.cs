namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The confirmation of a checked import, sealed apart from its order: which file was confirmed, and which report its owner
/// was shown.
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="UserId">Who confirmed it.</param>
/// <param name="Source">The SHA-256 of the file.</param>
/// <param name="Report">The SHA-256 of the report.</param>
/// <param name="Stamp">The fingerprint of the account's security stamp.</param>
/// <param name="SteppedUp">Whether the person had just confirmed with the second factor.</param>
/// <param name="IpAddress">The address the confirmation came from.</param>
/// <param name="UserAgent">The browser it came from.</param>
/// <param name="TraceParent">The trace of the request.</param>
/// <param name="ConfirmedAt">The moment.</param>
internal sealed record JobConfirmation(
    Guid JobId,
    Guid UserId,
    string Source,
    string Report,
    string Stamp,
    bool SteppedUp,
    string? IpAddress,
    string? UserAgent,
    string? TraceParent,
    DateTimeOffset ConfirmedAt);
