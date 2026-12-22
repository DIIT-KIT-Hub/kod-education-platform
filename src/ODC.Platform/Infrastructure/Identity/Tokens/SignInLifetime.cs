namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// How long a sign-in still lasts.
/// </summary>
/// <param name="Left">The time until it ends when nothing more is heard of the person.</param>
/// <param name="CanExtend">Whether activity moves that end: not once it is the end of the absolute lifetime.</param>
public sealed record SignInLifetime(TimeSpan Left, bool CanExtend);
