using Microsoft.AspNetCore.WebUtilities;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// The addresses of a sign-in at a provider: the one the provider sends the browser back to and the pages of the client it
/// goes on with. Of what the provider's answer holds nothing is written into them.
/// </summary>
internal static class SsoAddresses
{
    /// <summary>
    /// The error code of a provider that does not answer.
    /// </summary>
    public const string UnavailableCode = "sso_unavailable";

    /// <summary>
    /// The one address every provider sends the browser back to.
    /// </summary>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The redirect URI to register at the provider.</returns>
    public static string RedirectUri(string siteUrl) => $"{siteUrl.TrimEnd('/')}{ApiRoutes.Root}/auth/sso/callback";

    /// <summary>
    /// The sign-in page with the code of a refusal.
    /// </summary>
    /// <param name="refusal">The refusal.</param>
    /// <param name="ceremony">The sign-in, when it is known.</param>
    /// <returns>The address.</returns>
    public static string Refused(SsoRefusal refusal, SsoCeremony? ceremony)
    {
        var code = refusal switch
        {
            SsoRefusal.NoAccount => "sso_no_account",
            SsoRefusal.Unavailable => UnavailableCode,
            _ => "sso_failed",
        };
        return QueryHelpers.AddQueryString("/account/login", Query(ceremony, rememberMe: false, code));
    }

    /// <summary>
    /// The page of the second factor, or of its enrolment, as after a right password.
    /// </summary>
    /// <param name="next">The step.</param>
    /// <param name="ceremony">The sign-in.</param>
    /// <returns>The address.</returns>
    public static string Next(SignInStep next, SsoCeremony ceremony)
        => QueryHelpers.AddQueryString(next == SignInStep.Setup ? "/account/setup-authenticator" : "/account/login-2fa", Query(ceremony, ceremony.RememberMe, code: null));

    /// <summary>
    /// The query the pages of the sign-in hand to each other (<c>flowUrl</c> of the client). The page the person wanted is
    /// what this browser sent itself, and the client goes only to a path of its own.
    /// </summary>
    /// <param name="ceremony">The sign-in.</param>
    /// <param name="rememberMe">Whether to name the choice to stay signed in.</param>
    /// <param name="code">The refusal.</param>
    /// <returns>The parameters.</returns>
    private static Dictionary<string, string?> Query(SsoCeremony? ceremony, bool rememberMe, string? code)
    {
        var query = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (code is not null)
        {
            query["sso"] = code;
        }

        if (ceremony?.ReturnUrl is { Length: > 0 } wanted)
        {
            query["returnUrl"] = wanted;
        }

        if (rememberMe)
        {
            query["rememberMe"] = "1";
        }

        return query;
    }
}
