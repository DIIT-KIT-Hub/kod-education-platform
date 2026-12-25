using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Scim.Connections.Options;
using ODC.Modules.Integrations.Scim.Connections.Persistence;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.CreateScimConnection;

/// <summary>
/// Creates the connection when the administrator could give the role in the unit themselves and it administers nobody, tells
/// them by e-mail and answers the token once.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="organization">The organization.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="provisioning">What a connection may give.</param>
/// <param name="issuing">Saves the connection.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
internal sealed class CreateScimConnectionHandler(
    MasterDbContext db,
    OrganizationContext organization,
    ICurrentUser currentUser,
    IAccountProvisioning provisioning,
    ScimIssuing issuing,
    IOptions<ScimOptions> options,
    TimeProvider time) : IRequestHandler<CreateScimConnectionCommand, Result<ScimTokenDto>>
{
    /// <summary>The code of the limit of an organization.</summary>
    public const string LimitCode = "scim_connection_limit";

    /// <inheritdoc />
    public async Task<Result<ScimTokenDto>> HandleAsync(CreateScimConnectionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (issuing.CheckLifetime(request.LifetimeDays) is { } lifetime)
        {
            return lifetime;
        }

        var target = await provisioning.CheckTargetAsync(request.UnitId, request.RoleId, cancellationToken);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        return await issuing.IssueAsync(me, ct => AddAsync(me, request, ct), AuditActions.ScimConnectionCreated, request.LifetimeDays, cancellationToken);
    }

    /// <summary>
    /// Adds the connection within the limit of the organization.
    /// </summary>
    /// <param name="me">The administrator.</param>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, not saved yet.</returns>
    private async Task<Result<ScimConnection>> AddAsync(Guid me, CreateScimConnectionCommand request, CancellationToken cancellationToken)
    {
        var (here, limit) = (organization.Require().Id, options.Value.MaxPerOrganization);
        if (await db.ScimConnections.CountAsync(c => c.OrganizationId == here && c.EndedAt == null, cancellationToken) >= limit)
        {
            return Error.Conflict(Texts.T("В організації вже {0} з'єднань SCIM — це найбільша кількість. Відкличте зайве і створіть нове.", limit), LimitCode);
        }

        // Random, not ordered by time: its first characters are what the lists show.
        var connection = new ScimConnection(Guid.NewGuid(), here, request.Name, request.UnitId, request.RoleId, me, time.GetUtcNow());
        db.ScimConnections.Add(connection);
        return connection;
    }
}
