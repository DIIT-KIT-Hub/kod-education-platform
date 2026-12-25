using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.RemoveScimUser;

/// <summary>
/// Lets the account go, when the version the request names is the one there is.
/// </summary>
/// <param name="sources">The connections.</param>
/// <param name="provisioning">The accounts.</param>
internal sealed class RemoveScimUserHandler(ScimSources sources, IAccountProvisioning provisioning) : IRequestHandler<RemoveScimUserCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveScimUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await sources.FindAsync(request.ConnectionId, cancellationToken) is not { } source)
        {
            return Error.Unauthorized();
        }

        string? expected = null;
        if (request.IfMatch is { } condition)
        {
            if (await provisioning.FindAsync(source, request.Id, cancellationToken) is not { } current)
            {
                return Error.NotFound();
            }

            if (!ScimVersions.Match(condition, current.Version))
            {
                return ScimChanges.Precondition();
            }

            expected = current.Version;
        }

        var removed = await provisioning.RemoveAsync(source, request.Id, expected, cancellationToken);
        return !removed.IsSuccess && removed.Error.Code == ProvisioningCodes.VersionMismatch ? ScimChanges.Precondition(removed.Error) : removed;
    }
}
