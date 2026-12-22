using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeyStepUp;

/// <summary>
/// Begins a confirmation with a passkey: the browser is asked for one of the account's own passkeys, and the challenge
/// confirms this account alone, never a sign-in or a new passkey.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="passkeys">Makes the options.</param>
/// <param name="ceremonies">Keeps the challenge.</param>
/// <param name="httpContextAccessor">The current request.</param>
internal sealed class StartPasskeyStepUpHandler(
    ProfileAccount account,
    IPasskeyHandler<User> passkeys,
    PasskeyCeremonies ceremonies,
    IHttpContextAccessor httpContextAccessor) : IRequestHandler<StartPasskeyStepUpCommand, Result<PasskeyOptionsDto>>
{
    /// <inheritdoc />
    public async Task<Result<PasskeyOptionsDto>> HandleAsync(StartPasskeyStepUpCommand request, CancellationToken cancellationToken)
    {
        if (await account.LoadAsync(cancellationToken) is not { } user)
        {
            return Error.Unauthorized();
        }

        var options = await passkeys.MakeRequestOptionsAsync(user, httpContextAccessor.HttpContext!);
        ceremonies.Begin(PasskeyCeremony.StepUp, user.Id, options.AssertionState!);
        return new PasskeyOptionsDto(options.RequestOptionsJson);
    }
}
