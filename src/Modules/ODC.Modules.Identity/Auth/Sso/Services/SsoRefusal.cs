namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// What the sign-in page is told of a sign-in at a provider that did not succeed. The page learns nothing else: why exactly
/// is in the audit trail and the log.
/// </summary>
internal enum SsoRefusal
{
    /// <summary>The sign-in was refused (<c>sso_failed</c>).</summary>
    Failed = 0,

    /// <summary>The provider proved a person who has no account (<c>sso_no_account</c>).</summary>
    NoAccount = 1,

    /// <summary>The provider or a database the decision needs did not answer (<c>sso_unavailable</c>).</summary>
    Unavailable = 2,
}
