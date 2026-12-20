using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeySignIn;

/// <summary>
/// Begins a sign-in with a passkey. Nobody is named: the browser offers the passkeys it holds for the cabinet, so the
/// answer tells nothing of any account.
/// </summary>
/// <param name="passkeys">Makes the options and checks the answers.</param>
/// <param name="ceremonies">Keeps the challenge.</param>
/// <param name="httpContextAccessor">The current request.</param>
internal sealed class StartPasskeySignInHandler(IPasskeyHandler<User> passkeys, PasskeyCeremonies ceremonies, IHttpContextAccessor httpContextAccessor)
    : IRequestHandler<StartPasskeySignInCommand, Result<PasskeyOptionsDto>>
{
    /// <inheritdoc />
    public async Task<Result<PasskeyOptionsDto>> HandleAsync(StartPasskeySignInCommand request, CancellationToken cancellationToken)
    {
        var options = await passkeys.MakeRequestOptionsAsync(null, httpContextAccessor.HttpContext!);
        ceremonies.Begin(PasskeyCeremony.SignIn, Guid.Empty, options.AssertionState!);
        return new PasskeyOptionsDto(options.RequestOptionsJson);
    }
}
