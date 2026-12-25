namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// What the form of a new connection offers, and the address the identity system is given.
/// </summary>
/// <param name="BaseUrl">The base address of SCIM in this organization.</param>
/// <param name="Units">The units the administrator manages people in.</param>
/// <param name="Roles">The roles a connection may give.</param>
/// <param name="DefaultLifetimeDays">The life of a token offered first.</param>
/// <param name="LongestLifetimeDays">The longest life.</param>
/// <param name="MaxPerOrganization">How many connections the organization may have.</param>
public sealed record ScimOptionsDto(
    string BaseUrl,
    IReadOnlyList<ScimChoiceDto> Units,
    IReadOnlyList<ScimChoiceDto> Roles,
    int DefaultLifetimeDays,
    int LongestLifetimeDays,
    int MaxPerOrganization);
