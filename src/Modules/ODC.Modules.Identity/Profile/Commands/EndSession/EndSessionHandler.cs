using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.EndSession;

/// <summary>
/// Ends another sign-in of the current user, whose fresh confirmation the pipeline has checked. The family is deleted whatever
/// its generation is by now, so a renewal under way in that browser does not keep it, and its audit entry is written by the
/// same transaction; then this server forgets the sign-in and closes its live connections at once.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="standings">The sign-ins this server takes for standing.</param>
/// <param name="fresh">Keeps a sign-in on a new device from ending those of earlier ones.</param>
internal sealed class EndSessionHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    IAuditLogger audit,
    SignInStandings standings,
    FreshSignIns fresh) : IRequestHandler<EndSessionCommand, Result>
{
    /// <summary>
    /// The error code of the refusal to end the sign-in of the request.
    /// </summary>
    public const string CurrentSessionCode = "current_session";

    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (request.Id == request.CurrentId)
        {
            return Error.Validation(Texts.T("Це сеанс, у якому Ви працюєте зараз. Щоб завершити його, натисніть «Вийти» біля свого імені."), CurrentSessionCode);
        }

        if (await fresh.FindRefusalAsync(request.Id, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        // Not the request's token: a closed tab must not leave the sign-in alive.
        var ended = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                audit.Discard();
                var family = db.RefreshTokenFamilies.Where(f => f.Id == request.Id && f.UserId == me);
                var session = await family.Select(static f => new { f.CreatedAt, f.IpAddress }).FirstOrDefaultAsync(ct);
                if (session is null || await family.ExecuteDeleteAsync(ct) == 0)
                {
                    return false;
                }

                audit.Add(
                    AuditActions.SessionRevoked,
                    nameof(User),
                    me.ToString(),
                    $"Власник завершив свій вхід на іншому пристрої: вхід {session.CreatedAt:O}, адреса {session.IpAddress ?? "невідома"}",
                    AuditTrail.Platform);
                await db.SaveChangesAsync(ct);
                return true;
            },
            CancellationToken.None);
        if (!ended)
        {
            return Error.NotFound();
        }

        standings.Ended(request.Id);
        return Result.Success();
    }
}
