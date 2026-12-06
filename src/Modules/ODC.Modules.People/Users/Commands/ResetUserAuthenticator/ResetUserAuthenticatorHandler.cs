using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserAuthenticator;

/// <summary>
/// Resets the authenticator.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ResetUserAuthenticatorHandler(ICurrentUser currentUser, IIdentityService identity, UserDirectory directory, IAuditLogger audit)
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

        var result = await identity.ResetAuthenticatorAsync(user.Value);
        if (result.IsSuccess)
        {
            await audit.WriteAsync(AuditActions.AuthenticatorReset, currentUser.Id, currentUser.DisplayName, $"Скинуто автентифікатор {user.Value.Email}", cancellationToken);
        }

        return result;
    }
}
