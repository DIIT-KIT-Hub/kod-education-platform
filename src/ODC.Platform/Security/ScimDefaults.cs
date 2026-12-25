using System.Security.Claims;

namespace ODC.Platform.Security;

/// <summary>
/// What the platform knows of the provisioning connections (the module Integrations keeps them and checks their tokens): an
/// organization's identity system creates, changes and blocks accounts by SCIM 2.0. The identity of such a request names a
/// connection and its organization, never an account or a permission, and counts only at the addresses marked with
/// <see cref="ScimAttribute"/>.
/// </summary>
public static class ScimDefaults
{
    /// <summary>
    /// The authentication scheme (also the authentication type of the identity).
    /// </summary>
    public const string AuthenticationScheme = "Scim";

    /// <summary>
    /// The beginning of every token: a scanner of leaked secrets finds it by this.
    /// </summary>
#pragma warning disable S6418 // the beginning of every token, not a secret
    public const string TokenPrefix = "odc_scim_";
#pragma warning restore S6418

    /// <summary>The claim with the connection.</summary>
    public const string ConnectionClaim = "odc:scim_connection";

    /// <summary>The claim with the connection's name.</summary>
    public const string NameClaim = "odc:scim_name";

    /// <summary>The claim with the organization the connection belongs to.</summary>
    public const string OrganizationClaim = "odc:scim_organization";

    /// <summary>
    /// The beginning of the client the audit trail names for a request of a connection.
    /// </summary>
    public const string ClientMarker = "odc-scim/";

    /// <summary>
    /// The beginning of the header that carries a token.
    /// </summary>
    private const string Header = "Bearer " + TokenPrefix;

    /// <summary>
    /// Whether the address of a request is one of SCIM.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> for a marked address.</returns>
    public static bool IsFor(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetEndpoint()?.Metadata.GetMetadata<ScimAttribute>() is not null;
    }

    /// <summary>
    /// Whether a request presents the token of a connection (a right one or not): it is authenticated by the token alone.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    public static bool IsPresented(HttpRequest request) => ReadToken(request) is not null;

    /// <summary>
    /// Reads the token a request presents.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The token as it was sent, or <see langword="null"/> without one. Several headers present no token in force:
    /// what comes back then matches none.</returns>
    public static string? ReadToken(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = request.Headers.Authorization;
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is { } value && value.StartsWith(Header, StringComparison.OrdinalIgnoreCase))
            {
                return values.Count == 1 ? value["Bearer ".Length..].Trim() : string.Empty;
            }
        }

        return null;
    }

    /// <summary>
    /// The organization of the connection a request was authenticated with.
    /// </summary>
    /// <param name="user">The identity of the request.</param>
    /// <returns>The organization, or <see langword="null"/> for anybody but a connection.</returns>
    public static Guid? OrganizationOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.ScimConnectionId is not null && Guid.TryParse(user.FindFirstValue(OrganizationClaim), out var id) ? id : null;
    }
}
