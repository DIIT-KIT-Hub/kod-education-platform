namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// A unit or a role the form of a new connection offers.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
public sealed record ScimChoiceDto(Guid Id, string Name);
