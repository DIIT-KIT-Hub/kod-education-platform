namespace ODC.Modules.People.Roles.Dtos;

/// <summary>
/// A role option for select inputs.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
public sealed record RoleOptionDto(Guid Id, string Code, string Name);
