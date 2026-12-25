using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.ReplaceScimUser;

/// <summary>
/// Changes the account to the person the resource describes.
/// </summary>
/// <param name="changes">Changes the accounts.</param>
internal sealed class ReplaceScimUserHandler(ScimChanges changes) : IRequestHandler<ReplaceScimUserCommand, Result<ProvisionedAccountDto>>
{
    /// <inheritdoc />
    public Task<Result<ProvisionedAccountDto>> HandleAsync(ReplaceScimUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return changes.ApplyAsync(request.ConnectionId, request.Id, request.IfMatch, current => ScimDraft.Read(request.Body, current), cancellationToken);
    }
}
