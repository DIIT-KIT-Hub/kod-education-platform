namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// A sign-in that stands, as the database told it: its family exists, has not expired and is bound to the current security
/// stamp of an active account. It carries who the person is, too: names and the address are no part of the access token
/// (NIST SP 800-63B-4 §5.1.1: a session cookie holds no cleartext personal information), the request learns them here.
/// </summary>
/// <param name="UserId">The account.</param>
/// <param name="SecurityStamp">The stamp the family is bound to.</param>
/// <param name="ExpiresAt">When the sign-in ends without activity.</param>
/// <param name="FullName">The full name.</param>
/// <param name="ShortName">The name with initials.</param>
/// <param name="Email">The e-mail address (login).</param>
public sealed record SignInStanding(Guid UserId, string SecurityStamp, DateTimeOffset ExpiresAt, string FullName, string ShortName, string Email);
