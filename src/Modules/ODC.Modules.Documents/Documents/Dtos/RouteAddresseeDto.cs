using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A position or a group a step of a route may be addressed to.
/// </summary>
/// <param name="Kind">Whether it is a position or a group.</param>
/// <param name="SourceId">The unit of the position, or the group.</param>
/// <param name="RoleId">The role of the position.</param>
/// <param name="Name">What it is called.</param>
public sealed record RouteAddresseeDto(RouteSourceKind Kind, Guid SourceId, Guid? RoleId, string Name);
