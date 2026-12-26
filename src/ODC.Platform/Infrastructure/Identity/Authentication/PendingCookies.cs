using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// What the token cookies of a response will be.
/// </summary>
/// <param name="Family">The sign-in whose tokens they carry, or <see langword="null"/> to remove them (only the access cookie
/// with <paramref name="DropsAccess"/>).</param>
/// <param name="Access">Its access token; <see langword="null"/> when none could be signed, so only a rotated refresh token is
/// written and the access cookie the browser has stays, unless <paramref name="DropsAccess"/>.</param>
/// <param name="Begins">Whether the sign-in begins with this response: the browser is then offered the binding to its
/// device.</param>
/// <param name="DropsAccess">Whether the browser loses its access cookie and keeps its sign-in
/// (<see cref="SignInCookies.DropAccess"/>).</param>
internal sealed record PendingCookies(RefreshResult? Family, IssuedAccessToken? Access, bool Begins, bool DropsAccess = false);
