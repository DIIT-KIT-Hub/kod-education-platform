namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// The provisioning connection that acts, in the organization of the unit of work.
/// </summary>
/// <param name="ConnectionId">The connection.</param>
/// <param name="ConnectionName">Its name: the card of an account it created shows it.</param>
/// <param name="UnitId">The unit new people get a position in.</param>
/// <param name="RoleId">The role of that position.</param>
/// <param name="Former">The revoked connections of the same organization: this one may take their people over.</param>
public sealed record ProvisioningSourceDto(Guid ConnectionId, string ConnectionName, Guid UnitId, Guid RoleId, IReadOnlyList<Guid> Former);
