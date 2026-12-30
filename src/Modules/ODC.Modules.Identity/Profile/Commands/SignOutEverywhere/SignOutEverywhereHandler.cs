using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;

/// <summary>
/// Changes the security stamp; the sign-in of this browser goes on under the new one
/// (<see cref="IIdentityService.EndOtherSessionsAsync"/>, review R1-A03).
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="fresh">Keeps a sign-in on a new device from ending those of earlier ones.</param>
internal sealed class SignOutEverywhereHandler(ProfileAccount account, IIdentityService identity, IAuditLogger audit, FreshSignIns fresh) : IRequestHandler<SignOutEverywhereCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SignOutEverywhereCommand request, CancellationToken cancellationToken)
    {
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await fresh.FindRefusalAsync(null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        // Written by the save that changes the stamp (review R4-W05).
        audit.AddFor(AuditActions.SessionRevoked, user.Id, user.FullName, "Вихід на всіх інших пристроях");
        await identity.EndOtherSessionsAsync(user);
        return Result.Success();
    }
}
