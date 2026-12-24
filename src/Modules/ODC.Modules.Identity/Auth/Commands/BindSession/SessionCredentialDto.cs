using System.Text.Json.Serialization;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// A cookie the browser keeps fresh.
/// </summary>
/// <param name="Type">The kind of the credential: <c>cookie</c>.</param>
/// <param name="Name">The name of the cookie.</param>
/// <param name="Attributes">Its attributes, as the answers set them.</param>
public sealed record SessionCredentialDto(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("attributes")] string Attributes);
