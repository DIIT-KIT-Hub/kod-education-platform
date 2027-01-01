namespace ODC.Modules.Identity.Auth.Saml.Dtos;

/// <summary>
/// What a SAML 2.0 provider is told of the cabinet, the same for every provider.
/// </summary>
/// <param name="EntityId">The cabinet's entity ID (the audience of every assertion).</param>
/// <param name="AcsUrl">The address the provider answers to with HTTP-POST (Assertion Consumer Service).</param>
/// <param name="MetadataUrl">The address of the cabinet's metadata.</param>
public sealed record SamlServiceDto(string EntityId, string AcsUrl, string MetadataUrl);
