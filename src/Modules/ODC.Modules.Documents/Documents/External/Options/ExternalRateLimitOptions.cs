using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.External.Options;

/// <summary>
/// The limits of the signing by people without an account, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class ExternalRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many letters with invitations one author sends a day in an organization (counted in its database).
    /// </summary>
    [Range(1, 10_000)]
    public int ExternalInvitations { get; set; } = 50;

    /// <summary>
    /// Gets or sets how many codes one client address tries in ten minutes.
    /// </summary>
    [Range(1, 10_000)]
    public int ExternalCode { get; set; } = 30;
}
