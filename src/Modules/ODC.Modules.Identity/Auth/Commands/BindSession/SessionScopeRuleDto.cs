using System.Text.Json.Serialization;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// A rule about the addresses of a bound sign-in.
/// </summary>
/// <param name="Type">Whether they belong to it (<c>include</c>, <c>exclude</c>).</param>
/// <param name="Domain">The hosts (<c>*</c> for every one).</param>
/// <param name="Path">The address, with everything under it.</param>
public sealed record SessionScopeRuleDto(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("domain")] string Domain,
    [property: JsonPropertyName("path")] string Path);
