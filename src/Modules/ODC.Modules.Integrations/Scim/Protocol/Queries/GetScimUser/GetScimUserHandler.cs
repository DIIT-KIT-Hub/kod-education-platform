using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimUser;

/// <summary>
/// Finds the account among those of the connection: any other is not there.
/// </summary>
/// <param name="sources">The connections.</param>
/// <param name="provisioning">The accounts.</param>
internal sealed class GetScimUserHandler(ScimSources sources, IAccountProvisioning provisioning) : IRequestHandler<GetScimUserQuery, Result<ProvisionedAccountDto>>
{
    /// <inheritdoc />
    public async Task<Result<ProvisionedAccountDto>> HandleAsync(GetScimUserQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await sources.FindAsync(request.ConnectionId, cancellationToken) is not { } source)
        {
            return Error.Unauthorized();
        }

        return await provisioning.FindAsync(source, request.Id, cancellationToken) is { } account ? account : Error.NotFound();
    }
}
