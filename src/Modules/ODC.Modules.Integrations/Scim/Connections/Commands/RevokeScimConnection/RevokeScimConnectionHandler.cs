using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Commands.RevokeScimConnection;

/// <summary>
/// Ends a connection the administrator sees; one revoked before stays as it is.
/// </summary>
/// <param name="issuing">Finds and saves the connection.</param>
/// <param name="time">The clock.</param>
internal sealed class RevokeScimConnectionHandler(ScimIssuing issuing, TimeProvider time) : IRequestHandler<RevokeScimConnectionCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeScimConnectionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var revoked = await issuing.ChangeAsync<bool>(
            async ct =>
            {
                var connection = await (await issuing.FindAsync(ct)).AsTracking().FirstOrDefaultAsync(c => c.Id == request.Id, ct);
                if (connection is null)
                {
                    return Error.NotFound();
                }

                if (!connection.End(time.GetUtcNow()))
                {
                    return false;
                }

                issuing.Audit(AuditActions.ScimConnectionRevoked, connection, string.Empty);
                return true;
            },
            cancellationToken);
        return revoked.IsSuccess ? Result.Success() : revoked.Error;
    }
}
