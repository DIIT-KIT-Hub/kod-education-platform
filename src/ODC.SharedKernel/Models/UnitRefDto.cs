namespace ODC.SharedKernel.Models;

/// <summary>
/// A lightweight reference to an organization unit.
/// </summary>
/// <param name="Id">The unit identifier.</param>
/// <param name="Name">The unit name.</param>
public sealed record UnitRefDto(Guid Id, string Name);
