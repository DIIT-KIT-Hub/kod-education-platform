using System.Text.Json.Serialization;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// What the browser needs to keep a bound sign-in alive: the session instructions of the W3C draft, whose names it fixes.
/// </summary>
/// <param name="SessionIdentifier">The sign-in.</param>
/// <param name="RefreshUrl">Where to renew it.</param>
/// <param name="Scope">Which requests wait for a renewal.</param>
/// <param name="Credentials">The cookies the browser keeps fresh.</param>
public sealed record SessionInstructionsDto(
    [property: JsonPropertyName("session_identifier")] string SessionIdentifier,
    [property: JsonPropertyName("refresh_url")] string RefreshUrl,
    [property: JsonPropertyName("scope")] SessionScopeDto Scope,
    [property: JsonPropertyName("credentials")] IReadOnlyList<SessionCredentialDto> Credentials);
