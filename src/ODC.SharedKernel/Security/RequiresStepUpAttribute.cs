namespace ODC.SharedKernel.Security;

/// <summary>
/// Marks a request that changes who may do what (somebody else's account, rights, a whole organization) or takes one of the
/// person's own ways in away: it runs only when the person confirmed with a second factor, in this very sign-in, that it is
/// them, at most ten minutes ago (audit AUTH-01, OWASP ASVS 5.0 §7.5). A stolen session, an unlocked computer or a script of
/// a page has every right of the person, but neither their authenticator nor their passkey. A completed sign-in counts as a
/// confirmation. The pipeline checks it after <see cref="RequirePermissionAttribute"/> and answers 403
/// <c>step_up_required</c>; the client asks for the code and sends the request again. It takes no right from anybody. The
/// architecture tests list the requests that carry it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RequiresStepUpAttribute : Attribute
{
    /// <summary>
    /// The error code of a request that needs a fresh confirmation (403).
    /// </summary>
    public const string ErrorCode = "step_up_required";
}
