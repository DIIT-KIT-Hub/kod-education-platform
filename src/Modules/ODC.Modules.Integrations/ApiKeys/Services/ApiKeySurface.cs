using System.Collections.Frozen;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The addresses a request with an API key may call: this list and nothing else, whatever its scopes. A new endpoint is closed
/// to the keys until somebody adds it here on purpose (<c>docs/INTEGRATIONS.md</c> names the same addresses). Signing, the
/// profile, the sign-in, the live connection and the keys themselves stay with the person at the browser. So do the reads that
/// need a permission no key is given (<see cref="ApiKeyScopes"/>), such as the lists of the pages that manage the structure.
/// </summary>
internal static class ApiKeySurface
{
    /// <summary>
    /// Gets the allowed addresses: the method, a space, and the route without its root slash at the end.
    /// </summary>
    public static FrozenSet<string> Addresses { get; } = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "GET /api/v1/documents",
        "POST /api/v1/documents",
        "GET /api/v1/documents/author-units",
        "GET /api/v1/documents/signers",
        "GET /api/v1/documents/{id:guid}",
        "PUT /api/v1/documents/{id:guid}",
        "DELETE /api/v1/documents/{id:guid}",
        "GET /api/v1/documents/{id:guid}/edit",
        "GET /api/v1/documents/{id:guid}/file",
        "GET /api/v1/documents/{id:guid}/history",
        "GET /api/v1/documents/{id:guid}/links",
        "GET /api/v1/documents/{id:guid}/signatures",
        "GET /api/v1/documents/{id:guid}/signatures/{signatureId:guid}/file",
        "GET /api/v1/documents/{id:guid}/annulled-signatures/{signatureId:guid}/file",
        "GET /api/v1/documents/{id:guid}/annulled-signatures/{signatureId:guid}/document",
        "PUT /api/v1/documents/{id:guid}/status",
        "POST /api/v1/documents/{id:guid}/restore",
        "GET /api/v1/document-types",
        "GET /api/v1/saved-routes",
        "POST /api/v1/saved-routes",
        "PUT /api/v1/saved-routes/{id:guid}",
        "DELETE /api/v1/saved-routes/{id:guid}",
        "GET /api/v1/organization-units",
        "GET /api/v1/organization-units/{id:guid}",
        "GET /api/v1/organization-units/{id:guid}/staff",
        "GET /api/v1/mcp",
        "POST /api/v1/mcp",
        "DELETE /api/v1/mcp");

    /// <summary>
    /// Whether a key may call an endpoint.
    /// </summary>
    /// <param name="method">The method of the request.</param>
    /// <param name="endpoint">The endpoint that would answer.</param>
    /// <returns>The result.</returns>
    public static bool Allows(string method, Endpoint? endpoint)
        => endpoint is RouteEndpoint { RoutePattern.RawText: { } route } && Addresses.Contains($"{method} /{route.Trim('/')}");
}
