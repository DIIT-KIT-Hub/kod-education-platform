using System.Collections.Frozen;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The addresses a person without an account reaches, and nothing else: their cookie counts nowhere but here. An address
/// marked for them and left out here answers 401 (<c>ExternalSurfaceTests</c>).
/// </summary>
internal static class ExternalSurface
{
    /// <summary>
    /// Gets the addresses: the method and the route.
    /// </summary>
    public static FrozenSet<string> Addresses { get; } = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "GET /api/v1/external-signing/session",
        "DELETE /api/v1/external-signing/session",
        "POST /api/v1/external-signing/code",
        "POST /api/v1/external-signing/challenge",
        "POST /api/v1/external-signing/identification",
        "GET /api/v1/external-signing/document",
        "GET /api/v1/external-signing/document/file",
        "GET /api/v1/external-signing/document/signed-file",
        "POST /api/v1/external-signing/document/signing-session",
        "DELETE /api/v1/external-signing/document/signing-session",
        "POST /api/v1/external-signing/document/signatures",
        "POST /api/v1/external-signing/document/refusal",
        "GET /api/v1/external-signing/eusign/proxy",
        "POST /api/v1/external-signing/eusign/proxy",
        "GET /api/v1/external-signing/eusign/certificates",
        "GET /api/v1/external-signing/eusign/providers");

    /// <summary>
    /// Whether an address is one of them.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="endpoint">The endpoint of the request.</param>
    /// <returns><see langword="true"/> for one of the list.</returns>
    public static bool Allows(string method, Endpoint? endpoint)
        => endpoint is RouteEndpoint { RoutePattern.RawText: { } route } && Addresses.Contains($"{method} /{route.Trim('/')}");
}
