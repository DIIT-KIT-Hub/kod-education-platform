using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListSessions;

/// <summary>
/// Lists the sign-ins of the current user that still stand — not expired and bound to the account's current security stamp —,
/// the one active last first.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="lifetime">The lifetime of a sign-in.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="fresh">Tells which of them the current one may end.</param>
internal sealed class ListSessionsHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    IOptions<SessionLifetimeOptions> lifetime,
    TimeProvider timeProvider,
    FreshSignIns fresh) : IRequestHandler<ListSessionsQuery, Result<IReadOnlyList<ActiveSessionDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ActiveSessionDto>>> HandleAsync(ListSessionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var now = timeProvider.GetUtcNow();
        var sessions = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.UserId == me && f.ExpiresAt > now && db.Users.Any(u => u.Id == me && u.IsActive && u.SecurityStamp == f.SecurityStamp))
            .OrderByDescending(static f => f.LastActivityAt)
            .ThenBy(static f => f.Id)
            .Select(static f => new { f.Id, f.IsPersistent, f.UserAgent, f.IpAddress, f.CreatedAt, f.LastActivityAt, f.ExpiresAt, IsDeviceBound = f.BindingConfirmedAt != null, f.DeviceSince })
            .ToListAsync(cancellationToken);
        var since = sessions.Find(s => s.Id == request.CurrentId)?.DeviceSince;
        return sessions.ConvertAll(s => new ActiveSessionDto(
            s.Id,
            s.Id == request.CurrentId,
            s.IsPersistent,
            s.UserAgent,
            s.IpAddress,
            s.CreatedAt,
            s.LastActivityAt,
            s.ExpiresAt,
            s.CreatedAt + lifetime.Value.AbsoluteLifetime,
            s.IsDeviceBound,
            s.Id != request.CurrentId && fresh.MayEnd(since, s.DeviceSince),
            s.Id == request.CurrentId ? fresh.FreshUntil(since) : null));
    }
}
