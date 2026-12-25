using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.CreateScimUser;

/// <summary>
/// Reads the person and hands them to the accounts.
/// </summary>
/// <param name="sources">The connections.</param>
/// <param name="provisioning">The accounts.</param>
internal sealed class CreateScimUserHandler(ScimSources sources, IAccountProvisioning provisioning) : IRequestHandler<CreateScimUserCommand, Result<ProvisionedAccountDto>>
{
    /// <inheritdoc />
    public async Task<Result<ProvisionedAccountDto>> HandleAsync(CreateScimUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await sources.FindAsync(request.ConnectionId, cancellationToken) is not { } source)
        {
            return Error.Unauthorized();
        }

        var profile = ScimDraft.Read(request.Body, null);
        return profile.IsSuccess ? await provisioning.CreateAsync(source, profile.Value, cancellationToken) : profile.Error;
    }
}
