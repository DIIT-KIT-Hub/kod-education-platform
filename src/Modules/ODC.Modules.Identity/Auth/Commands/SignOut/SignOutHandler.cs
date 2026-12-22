using Microsoft.AspNetCore.Identity;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignOut;

/// <summary>
/// Records the sign-out and ends the sign-in, to the end even when the tab that asked is closed already.
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SignOutHandler(SignInManager<User> signInManager, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<SignOutCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SignOutCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is { } me)
        {
            await audit.WriteAsync(AuditActions.SignOut, me, currentUser.DisplayName, null, CancellationToken.None);
        }

        await signInManager.SignOutAsync();
        return Result.Success();
    }
}
