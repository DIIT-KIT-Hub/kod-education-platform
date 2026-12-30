namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What was ordered, sealed with Data Protection beside the row of the job (<see cref="JobSeals"/>): the row alone runs
/// nothing.
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="OrganizationId">The organization it was ordered in.</param>
/// <param name="UserId">Who ordered it.</param>
/// <param name="Direction">Whether a file is made or read.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Version">The version of the kind.</param>
/// <param name="Format">The format of an export.</param>
/// <param name="Parameters">The SHA-256 of the parameters.</param>
/// <param name="Source">The SHA-256 of the given file.</param>
/// <param name="Stamp">The fingerprint of the account's security stamp.</param>
/// <param name="SteppedUp">Whether the person had just confirmed with the second factor.</param>
/// <param name="IpAddress">The address the order came from.</param>
/// <param name="UserAgent">The browser it came from.</param>
/// <param name="TraceParent">The trace of the request, which the job goes on with.</param>
/// <param name="OrderedAt">The moment.</param>
internal sealed record JobOrder(
    Guid JobId,
    Guid OrganizationId,
    Guid UserId,
    JobDirection Direction,
    string Kind,
    int Version,
    string? Format,
    string Parameters,
    string? Source,
    string Stamp,
    bool SteppedUp,
    string? IpAddress,
    string? UserAgent,
    string? TraceParent,
    DateTimeOffset OrderedAt);
