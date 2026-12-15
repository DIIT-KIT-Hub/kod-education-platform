using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserAuthenticator;

/// <summary>
/// Resets the authenticator.
/// </summary>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ResetUserAuthenticatorHandler(IIdentityService identity, UserDirectory directory, IAuditLogger audit)
    : IRequestHandler<ResetUserAuthenticatorCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ResetUserAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        // The owner's notice (review R1-X02) and the audit entry go into the first save of the reset, the one that takes the
        // authenticator away and ends the sessions (review R4-W05).
        directory.QueueAuthenticatorResetNotice(user.Value);
        audit.Add(AuditActions.AuthenticatorReset, nameof(User), user.Value.Id.ToString(), $"Скинуто автентифікатор {user.Value.Email}", AuditTrail.Platform);
        var result = await identity.ResetAuthenticatorAsync(user.Value);
        if (!result.IsSuccess)
        {
            directory.DiscardNotices();
            audit.Discard();
        }

        return result;
    }
}
