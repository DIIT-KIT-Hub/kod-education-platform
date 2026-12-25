using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Contracts.Services;

/// <summary>
/// The accounts an organization's identity system keeps through a provisioning connection, in the organization of the unit of
/// work. A connection may do less than an administrator: it sees and changes only the accounts it created (or took over from
/// a revoked connection), never one that works in another organization too or holds more than the connection's role grants,
/// and never a password, an authenticator, a taxpayer number or a position it did not give. Every change is audited in the
/// organization's trail.
/// </summary>
public interface IAccountProvisioning
{
    /// <summary>
    /// Whether the current administrator may let a connection give a role in a unit: within what they administer, a role they
    /// may give themselves, and one that administers nobody.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="roleId">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or why not.</returns>
    Task<Result> CheckTargetAsync(Guid unitId, Guid roleId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether a connection may ever give a role with these permissions: none that reaches beyond the organization and none
    /// that administers people.
    /// </summary>
    /// <param name="permissions">The permissions of the role.</param>
    /// <returns>The result.</returns>
    bool IsRoleAllowed(IEnumerable<string> permissions);

    /// <summary>
    /// Lists the accounts of a connection in the order they were created.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="filter">Which of them.</param>
    /// <param name="skip">How many to pass over.</param>
    /// <param name="take">How many to read at most; none with zero, the count alone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    Task<ProvisionedPageDto> ListAsync(ProvisioningSourceDto source, ProvisionedFilterDto filter, int skip, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Finds an account of a connection.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="id">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <see langword="null"/> when the connection keeps none like that.</returns>
    Task<ProvisionedAccountDto?> FindAsync(ProvisioningSourceDto source, Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an account with a position in the unit of the connection and invites the person, or takes over one that a
    /// connection of this organization created before and nobody keeps now.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="profile">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or a refusal (<see cref="ProvisioningCodes"/>).</returns>
    Task<Result<ProvisionedAccountDto>> CreateAsync(ProvisioningSourceDto source, ProvisionedProfileDto profile, CancellationToken cancellationToken);

    /// <summary>
    /// Changes an account of a connection: a new address is unproven until its owner proves it, blocking ends the sign-ins,
    /// unblocking calls an account without a password to its activation.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="id">The account.</param>
    /// <param name="expectedVersion">The version the change was made from, or <see langword="null"/> for whatever is there.</param>
    /// <param name="profile">The person as they should be.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or a refusal (<see cref="ProvisioningCodes"/>).</returns>
    Task<Result<ProvisionedAccountDto>> ChangeAsync(ProvisioningSourceDto source, Guid id, string? expectedVersion, ProvisionedProfileDto profile, CancellationToken cancellationToken);

    /// <summary>
    /// Lets an account of a connection go: blocks it, ends its sign-ins and takes away the position the connection gave. The
    /// account itself stays.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="id">The account.</param>
    /// <param name="expectedVersion">The version the caller read, or <see langword="null"/> for whatever is there.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or a refusal (<see cref="ProvisioningCodes"/>).</returns>
    Task<Result> RemoveAsync(ProvisioningSourceDto source, Guid id, string? expectedVersion, CancellationToken cancellationToken);
}
