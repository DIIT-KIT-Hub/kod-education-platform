using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.PatchScimUser;

/// <summary>
/// Applies the operations to the account as it is.
/// </summary>
/// <param name="changes">Changes the accounts.</param>
internal sealed class PatchScimUserHandler(ScimChanges changes) : IRequestHandler<PatchScimUserCommand, Result<ProvisionedAccountDto>>
{
    /// <inheritdoc />
    public Task<Result<ProvisionedAccountDto>> HandleAsync(PatchScimUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return changes.ApplyAsync(request.ConnectionId, request.Id, request.IfMatch, current => ScimPatch.Apply(request.Body, current), cancellationToken);
    }
}
