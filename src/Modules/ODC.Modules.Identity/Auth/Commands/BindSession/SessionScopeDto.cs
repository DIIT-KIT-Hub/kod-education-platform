using System.Text.Json.Serialization;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// The requests of a bound sign-in.
/// </summary>
/// <param name="Origin">The origin.</param>
/// <param name="IncludeSite">Whether the other hosts of the site belong to it: never, the cookies are this host's.</param>
/// <param name="ScopeSpecification">The rules by address; the last one that matches decides.</param>
public sealed record SessionScopeDto(
    [property: JsonPropertyName("origin")] string Origin,
    [property: JsonPropertyName("include_site")] bool IncludeSite,
    [property: JsonPropertyName("scope_specification")] IReadOnlyList<SessionScopeRuleDto> ScopeSpecification);
