namespace ODC.Modules.Identity.Profile.Queries.ListSessions;

/// <summary>
/// An active sign-in of the person's account. It holds no token and no key.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="IsCurrent">Whether the request came from this very sign-in.</param>
/// <param name="IsPersistent">Whether the sign-in survives closing the browser ("remember me").</param>
/// <param name="UserAgent">The browser as it named itself last, if it did.</param>
/// <param name="IpAddress">The network address it was last seen from, if known.</param>
/// <param name="CreatedAt">When the person signed in.</param>
/// <param name="LastActivityAt">When the person was last active in it.</param>
/// <param name="ExpiresAt">When it ends without further activity.</param>
/// <param name="AbsoluteExpiresAt">When it ends whatever the activity.</param>
/// <param name="IsDeviceBound">Whether only the key of its device renews it, so its copied cookies are soon good for
/// nothing.</param>
/// <param name="CanEnd">Whether the sign-in of the request may end it: never itself, nor one of an earlier device while its own
/// is new to the account.</param>
/// <param name="FreshUntil">Until when the sign-in of the request, the current one alone, ends none of an earlier device; empty
/// once its device is no longer new.</param>
public sealed record ActiveSessionDto(
    Guid Id,
    bool IsCurrent,
    bool IsPersistent,
    string? UserAgent,
    string? IpAddress,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset AbsoluteExpiresAt,
    bool IsDeviceBound,
    bool CanEnd,
    DateTimeOffset? FreshUntil);
