using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RenewScimToken;

/// <summary>
/// Renews the token of a connection that is not revoked, by the rules of creating it: the administrator who gets the token must
/// be able to give its role in its unit today.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="provisioning">What a connection may give.</param>
/// <param name="issuing">Finds and saves the connection.</param>
internal sealed class RenewScimTokenHandler(ICurrentUser currentUser, IAccountProvisioning provisioning, ScimIssuing issuing)
    : IRequestHandler<RenewScimTokenCommand, Result<ScimTokenDto>>
{
    /// <inheritdoc />
    public async Task<Result<ScimTokenDto>> HandleAsync(RenewScimTokenCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (await FindAsync(request.Id, cancellationToken) is not { } connection)
        {
            return Error.NotFound();
        }

        if (issuing.CheckLifetime(request.LifetimeDays) is { } lifetime)
        {
            return lifetime;
        }

        var target = await provisioning.CheckTargetAsync(connection.OrganizationUnitId, connection.RoleId, cancellationToken);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        return await issuing.IssueAsync(
            me,
            async ct => await FindAsync(request.Id, ct) is { } current ? current : Error.NotFound(),
            AuditActions.ScimConnectionRenewed,
            request.LifetimeDays,
            cancellationToken);
    }

    /// <summary>
    /// Finds a connection of the administrator that is not revoked.
    /// </summary>
    /// <param name="id">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked connection, if any.</returns>
    private async Task<ScimConnection?> FindAsync(Guid id, CancellationToken cancellationToken)
        => await (await issuing.FindAsync(cancellationToken)).AsTracking().FirstOrDefaultAsync(c => c.Id == id && c.EndedAt == null, cancellationToken);
}
