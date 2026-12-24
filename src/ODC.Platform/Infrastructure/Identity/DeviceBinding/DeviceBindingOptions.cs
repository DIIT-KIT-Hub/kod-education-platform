using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Identity.DeviceBinding;

/// <summary>
/// The binding of a sign-in to a key the browser cannot give away (section <c>Authentication:DeviceBinding</c>; W3C Device
/// Bound Session Credentials).
/// </summary>
public sealed class DeviceBindingOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Authentication:DeviceBinding";

    /// <summary>
    /// Gets or sets a value indicating whether a new sign-in is offered the binding. Turning it off frees no sign-in that
    /// is bound already: it still renews only with its key.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets how long a challenge may be answered. The browser keeps the one of the last renewal for the next, so it
    /// is longer than an access token lives; an older one only costs the browser another round trip.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "01:00:00")]
    public TimeSpan ChallengeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how much earlier than its token the access cookie expires in the browser: a bound browser renews when
    /// the cookie is gone, so the token must still be good for a request already on its way. Never more than half of what
    /// the token has left.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:05:00")]
    public TimeSpan CookieMargin { get; set; } = TimeSpan.FromSeconds(30);
}
