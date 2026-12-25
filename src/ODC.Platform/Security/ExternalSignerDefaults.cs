using System.Security.Claims;

namespace ODC.Platform.Security;

/// <summary>
/// What the platform knows of a person who signs one document without an account (the module Documents keeps the
/// invitations and checks them). Their identity has neither an account nor a permission: it names an invitation and its
/// organization, and counts only at the addresses marked with <see cref="ExternalSignerAttribute"/>.
/// </summary>
public static class ExternalSignerDefaults
{
    /// <summary>
    /// The authentication scheme (also the authentication type of the identity).
    /// </summary>
    public const string AuthenticationScheme = "External";

    /// <summary>The claim with the invitation.</summary>
    public const string InvitationClaim = "odc:external_invitation";

    /// <summary>The claim with the organization that invited.</summary>
    public const string OrganizationClaim = "odc:external_organization";

    /// <summary>
    /// Whether the address of a request is one of the signing without an account.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> for a marked address.</returns>
    public static bool IsFor(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetEndpoint()?.Metadata.GetMetadata<ExternalSignerAttribute>() is not null;
    }

    /// <summary>
    /// The organization the invitation belongs to.
    /// </summary>
    /// <param name="user">The identity of the request.</param>
    /// <returns>The organization, or <see langword="null"/> for anybody but an invited person.</returns>
    public static Guid? OrganizationOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.ExternalInvitationId is not null && Guid.TryParse(user.FindFirstValue(OrganizationClaim), out var id) ? id : null;
    }
}
