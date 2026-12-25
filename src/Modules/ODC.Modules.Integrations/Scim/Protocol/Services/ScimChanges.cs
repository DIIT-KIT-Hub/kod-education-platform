using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// What replacing and patching a person share: the change is made from the version read here, so of two at once one is refused
/// instead of writing over the other.
/// </summary>
/// <param name="sources">The connections.</param>
/// <param name="provisioning">The accounts.</param>
internal sealed class ScimChanges(ScimSources sources, IAccountProvisioning provisioning)
{
    /// <summary>
    /// The refusal of a change whose condition does not hold.
    /// </summary>
    /// <param name="error">The refusal of the accounts, or <see langword="null"/>.</param>
    /// <returns>The error answered 412.</returns>
    public static Error Precondition(Error? error = null)
        => Error.Conflict(error?.Message ?? Error.Concurrency().Message, ScimErrors.Precondition);

    /// <summary>
    /// Changes an account.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="id">The account.</param>
    /// <param name="ifMatch">The condition of the request, if any.</param>
    /// <param name="change">Makes the person as they should be of the person as they are.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account as it is after the change.</returns>
    public async Task<Result<ProvisionedAccountDto>> ApplyAsync(
        Guid connectionId,
        Guid id,
        string? ifMatch,
        Func<ProvisionedProfileDto, Result<ProvisionedProfileDto>> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (await sources.FindAsync(connectionId, cancellationToken) is not { } source)
        {
            return Error.Unauthorized();
        }

        if (await provisioning.FindAsync(source, id, cancellationToken) is not { } current)
        {
            return Error.NotFound();
        }

        if (ifMatch is not null && !ScimVersions.Match(ifMatch, current.Version))
        {
            return Precondition();
        }

        var profile = change(current.Profile);
        if (!profile.IsSuccess)
        {
            return profile.Error;
        }

        var changed = await provisioning.ChangeAsync(source, id, current.Version, profile.Value, cancellationToken);
        return ifMatch is not null && !changed.IsSuccess && changed.Error.Code == ProvisioningCodes.VersionMismatch ? Precondition(changed.Error) : changed;
    }
}
