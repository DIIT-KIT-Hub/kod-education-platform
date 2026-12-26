namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The browser a refresh token came from.
/// </summary>
/// <param name="Address">Its address.</param>
/// <param name="UserAgent">Its user agent.</param>
public sealed record SignInClient(string? Address, string? UserAgent);
