using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ReportActivity;

/// <summary>
/// Moves the end of a sign-in after the person's activity.
/// </summary>
/// <param name="signIns">The sign-ins.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ReportActivityHandler(RefreshTokenStore signIns, ICurrentUser currentUser) : IRequestHandler<ReportActivityCommand, Result<SessionDto>>
{
    /// <inheritdoc />
    public async Task<Result<SessionDto>> HandleAsync(ReportActivityCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SessionTime.Describe(currentUser.Id is { } me ? await signIns.RecordActivityAsync(request.SignInId, me, TimeSpan.FromSeconds(request.SecondsAgo), cancellationToken) : null);
    }
}
