using ODC.Platform.Shared.Domain.Access;

namespace ODC.Platform.Infrastructure.Identity.SignIn;

/// <summary>
/// Claim types of the cabinet principal and of its access tokens: registered JWT claim names (RFC 7519, OpenID Connect)
/// for the standard ones, <c>odc:</c> names for the cabinet-specific ones. The names and the e-mail address are claims of the
/// request's principal only: the token never carries them (<see cref="Tokens.SignInStanding"/>).
/// </summary>
public static class AppClaimTypes
{
    /// <summary>The user identifier (<c>sub</c>); also the Identity user id claim.</summary>
    public const string Subject = "sub";

    /// <summary>The login (e-mail) of the user; also the Identity user name claim.</summary>
    public const string Name = "name";

    /// <summary>The e-mail address.</summary>
    public const string Email = "email";

    /// <summary>A role claim (not issued: access is decided by permissions).</summary>
    public const string Role = "role";

    /// <summary>An effective permission code (one claim per permission, a JSON array in the token).</summary>
    public const string Permission = PermissionClaimTypes.Permission;

    /// <summary>The full name of the user.</summary>
    public const string FullName = "odc:full_name";

    /// <summary>The short name (with initials) of the user.</summary>
    public const string ShortName = "odc:short_name";

    /// <summary>The chosen interface language (<c>uk</c>, <c>en</c>); absent when the user has not chosen one.</summary>
    public const string Language = "odc:lang";

    /// <summary>The profile photo (a media identifier); absent until the user uploads one.</summary>
    public const string Photo = "odc:photo";

    /// <summary>The authentication methods of the sign-in (RFC 8176, e.g. <c>mfa</c>).</summary>
    public const string AuthenticationMethod = "amr";

    /// <summary>When the user signed in (<c>auth_time</c>, OpenID Connect; seconds since the epoch).</summary>
    public const string AuthenticationTime = "auth_time";

    /// <summary>Set when the sign-in survives closing the browser ("remember me").</summary>
    public const string Persistent = "odc:persistent";

    /// <summary>The sign-in the token belongs to (<c>sid</c>, OpenID Connect): its refresh token family.</summary>
    public const string SessionId = "sid";

    /// <summary>
    /// A pending second-factor sign-in: the fingerprint of the account's security stamp
    /// (<see cref="Tokens.JwtTokenService.StampFingerprint"/>): a password reset, a block or "end all sessions" in
    /// between ends that sign-in too. The stamp itself never leaves the server.
    /// </summary>
    public const string PendingStamp = "odc:pending_stamp";

    /// <summary>
    /// A pending second-factor sign-in of a user without an authenticator: the key being enrolled, encrypted with Data
    /// Protection. It is saved to the account only once its first code is entered, so a key never waits on the account.
    /// </summary>
    public const string AuthenticatorDraft = "odc:authenticator_draft";

    /// <summary>
    /// A pending second-factor sign-in after an administrator's reset of the authenticator: the owner entered the code
    /// e-mailed to the account's address (its key, <see cref="Guards.SignInGuardStore.AddressKey"/>, never the address), so
    /// a new authenticator may be connected (audit AUTH-02).
    /// </summary>
    public const string MailboxProof = "odc:mailbox_proof";
}
