using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// What the token cookies of a response will be.
/// </summary>
/// <param name="Family">The sign-in whose tokens they carry, or <see langword="null"/> to remove them.</param>
/// <param name="Access">Its access token; <see langword="null"/> when none could be signed, so only a rotated refresh token is
/// written and the access cookie the browser has stays.</param>
/// <param name="Begins">Whether the sign-in begins with this response: the browser is then offered the binding to its
/// device.</param>
internal sealed record PendingCookies(RefreshResult? Family, IssuedAccessToken? Access, bool Begins);
