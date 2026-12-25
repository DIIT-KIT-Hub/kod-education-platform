namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A saved route by its name.
/// </summary>
/// <param name="Id">The route.</param>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether it is a base route of the organization.</param>
public sealed record SavedRouteNameDto(
    Guid Id,
    string Name,
    bool IsShared);
