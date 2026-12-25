using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Registration.Options;

/// <summary>
/// The rate limits of the registration (section <c>RateLimits</c>).
/// </summary>
public sealed class RegistrationRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times one person may register documents, or correct what a journal says of them, in an hour.
    /// </summary>
    [Range(1, 10_000)]
    public int Registrations { get; set; } = 600;

    /// <summary>
    /// Gets or sets how many times one person may change the journals in an hour.
    /// </summary>
    [Range(1, 10_000)]
    public int RegistrationJournals { get; set; } = 60;
}
