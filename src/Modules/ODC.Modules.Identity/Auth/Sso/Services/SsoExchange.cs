namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// The outcome of the exchange of a code.
/// </summary>
/// <param name="IdToken">The token, not checked yet.</param>
/// <param name="IsUnavailable">Whether the provider could not be asked, or refused the cabinet itself; else it refused the code.</param>
internal sealed record SsoExchange(string? IdToken, bool IsUnavailable)
{
    /// <summary>
    /// Gets the outcome of a code the provider refused.
    /// </summary>
    public static SsoExchange Refused { get; } = new(null, IsUnavailable: false);

    /// <summary>
    /// Gets the outcome of a provider that could not be asked.
    /// </summary>
    public static SsoExchange Unavailable { get; } = new(null, IsUnavailable: true);
}
