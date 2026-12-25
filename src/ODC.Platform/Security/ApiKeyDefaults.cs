using System.Security.Claims;
using ODC.SharedKernel.Access;

namespace ODC.Platform.Security;

/// <summary>
/// What the platform knows of the personal API keys (the module Integrations keeps them and checks them): how a request
/// presents one, the claims of its identity and what such a request may do. A request with a key works in one organization,
/// with the key's scopes of what its owner may do there at that moment, never with a cookie, a fresh confirmation or a
/// platform-wide power.
/// </summary>
public static class ApiKeyDefaults
{
    /// <summary>
    /// The authentication scheme of the keys (also the authentication type of their identity).
    /// </summary>
    public const string AuthenticationScheme = "ApiKey";

    /// <summary>
    /// The beginning of every key: a scanner of leaked secrets finds it by this.
    /// </summary>
#pragma warning disable S6418 // the beginning of every key, not a secret
    public const string TokenPrefix = "odc_pat_";
#pragma warning restore S6418

    /// <summary>The claim with the key's identifier.</summary>
    public const string KeyClaim = "odc:key";

    /// <summary>The claim with the key's name.</summary>
    public const string NameClaim = "odc:key_name";

    /// <summary>The claim with the organization the key works in.</summary>
    public const string OrganizationClaim = "odc:key_organization";

    /// <summary>The claim with a permission the key may use (one claim per scope).</summary>
    public const string ScopeClaim = "odc:key_scope";

    /// <summary>
    /// The beginning of the client the audit trail names for a request of a key.
    /// </summary>
    public const string ClientMarker = "odc-api-key/";

    /// <summary>
    /// The beginning of the header that carries a key.
    /// </summary>
    private const string Header = "Bearer " + TokenPrefix;

    /// <summary>
    /// Whether a request presents a key (a right one or not): it is authenticated by the key alone.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    public static bool IsPresented(HttpRequest request) => ReadToken(request) is not null;

    /// <summary>
    /// Reads the key a request presents.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The key as it was sent, or <see langword="null"/> without one. Several headers present no key in force: what
    /// comes back then matches none.</returns>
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
    /// The organization of the key a request was authenticated with.
    /// </summary>
    /// <param name="user">The principal.</param>
    /// <returns>The organization, or <see langword="null"/> for a request without a key.</returns>
    public static Guid? OrganizationOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.ApiKeyId is not null && Guid.TryParse(user.FindFirstValue(OrganizationClaim), out var id) ? id : null;
    }

    /// <summary>
    /// Leaves of the permissions the owner has in an organization those the key may use: its scopes in its own organization,
    /// nothing in any other, and nothing at all once the owner may use no keys there. A person signed in with a browser keeps
    /// everything.
    /// </summary>
    /// <param name="user">The principal of the request.</param>
    /// <param name="organizationId">The organization the permissions are of.</param>
    /// <param name="permissions">The owner's effective permissions there; those the key may not use are removed.</param>
    public static void Narrow(ClaimsPrincipal user, Guid organizationId, ISet<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(permissions);
        if (user.ApiKeyId is null)
        {
            return;
        }

        if (OrganizationOf(user) != organizationId || !permissions.Contains(Permissions.Integrations.Use))
        {
            permissions.Clear();
            return;
        }

        permissions.IntersectWith(user.FindAll(ScopeClaim).Select(static c => c.Value));
    }

    /// <summary>
    /// Names the client of a request for the audit trail: its user agent, and before it the key or the provisioning connection
    /// (<see cref="ScimDefaults"/>) that acts, if one does. The chain of the trail covers the text, so nobody changes afterwards
    /// which one it was. Another client that calls itself a key or a connection is marked as unverified.
    /// </summary>
    /// <param name="user">The principal.</param>
    /// <param name="userAgent">The user agent the client sent.</param>
    /// <returns>The text, or <see langword="null"/> when nothing is known.</returns>
    public static string? DescribeClient(ClaimsPrincipal user, string? userAgent)
    {
        ArgumentNullException.ThrowIfNull(user);
        var agent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent;
        if (user.ApiKeyId is { } key)
        {
            var name = user.FindFirstValue(NameClaim)?.Replace('"', '\'');
            return $"{ClientMarker}{key} \"{name}\" {agent}".TrimEnd();
        }

        if (user.ScimConnectionId is { } connection)
        {
            var name = user.FindFirstValue(ScimDefaults.NameClaim)?.Replace('"', '\'');
            return $"{ScimDefaults.ClientMarker}{connection} \"{name}\" {agent}".TrimEnd();
        }

        var pretends = agent is not null
            && (agent.Contains(ClientMarker, StringComparison.OrdinalIgnoreCase) || agent.Contains(ScimDefaults.ClientMarker, StringComparison.OrdinalIgnoreCase));
        return pretends ? $"(unverified) {agent}" : agent;
    }
}
