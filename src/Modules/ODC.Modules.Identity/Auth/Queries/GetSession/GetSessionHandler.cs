using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetSession;

/// <summary>
/// Reads the time left of a sign-in.
/// </summary>
/// <param name="signIns">The sign-ins.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class GetSessionHandler(RefreshTokenStore signIns, ICurrentUser currentUser) : IRequestHandler<GetSessionQuery, Result<SessionDto>>
{
    /// <inheritdoc />
    public async Task<Result<SessionDto>> HandleAsync(GetSessionQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SessionTime.Describe(currentUser.Id is { } me ? await signIns.GetLifetimeAsync(request.SignInId, me, cancellationToken) : null);
    }
}
