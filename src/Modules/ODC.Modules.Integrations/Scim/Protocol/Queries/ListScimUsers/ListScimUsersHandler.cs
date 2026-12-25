using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimUsers;

/// <summary>
/// Reads a page of the accounts of the connection.
/// </summary>
/// <param name="sources">The connections.</param>
/// <param name="provisioning">The accounts.</param>
internal sealed class ListScimUsersHandler(ScimSources sources, IAccountProvisioning provisioning) : IRequestHandler<ListScimUsersQuery, Result<ProvisionedPageDto>>
{
    /// <inheritdoc />
    public async Task<Result<ProvisionedPageDto>> HandleAsync(ListScimUsersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await sources.FindAsync(request.ConnectionId, cancellationToken) is not { } source)
        {
            return Error.Unauthorized();
        }

        var filter = ScimFilter.Read(request.Filter);
        return filter.IsSuccess
            ? await provisioning.ListAsync(source, filter.Value, request.StartIndex - 1, Math.Min(request.Count, ScimDiscovery.MaxResults), cancellationToken)
            : filter.Error;
    }
}
