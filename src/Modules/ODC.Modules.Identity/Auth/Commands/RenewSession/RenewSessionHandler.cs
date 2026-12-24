using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Commands.BindSession;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.RenewSession;

/// <summary>
/// Renews a bound sign-in by the refresh cookie and a proof of the device's key together. The rotation, its limits and what a
/// reused token means are <see cref="SignInRenewal"/>'s, the same as for any sign-in; what is decided here is only which
/// generation the proof answers for. Without a proof in force the browser gets a fresh challenge; a proof the key did not make
/// is refused and audited, and the sign-in goes on: whoever sent it could not renew it.
/// </summary>
/// <param name="refreshTokens">The refresh token store.</param>
/// <param name="challenges">The challenges.</param>
/// <param name="cookies">The token cookies of the request.</param>
/// <param name="renewal">Renews the sign-in.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="httpContextAccessor">The current request.</param>
internal sealed class RenewSessionHandler(
    RefreshTokenStore refreshTokens,
    DeviceChallenges challenges,
    SignInCookies cookies,
    SignInRenewal renewal,
    UserManager<User> userManager,
    IAuditLogger audit,
    IHttpContextAccessor httpContextAccessor) : IRequestHandler<RenewSessionCommand, Result<RenewalAnswer>>
{
    /// <inheritdoc />
    public async Task<Result<RenewalAnswer>> HandleAsync(RenewSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = httpContextAccessor.HttpContext!;
        if (!Guid.TryParseExact(request.SessionId, "D", out var signInId)
            || cookies.Read(context, JwtDefaults.RefreshTokenCookie) is not { Length: > 0 } refreshToken
            || await refreshTokens.FindDeviceAsync(refreshToken, cancellationToken) is not { Key: { } key } device
            || device.FamilyId != signInId)
        {
            // The session the browser remembers is not the one of its cookies (it signed out, or in again since), or there is
            // none: it forgets that one, and the cookies, which may be a newer sign-in's, stay as they are.
            return Ended();
        }

        var proven = RefreshTokenStore.NoProof;
        if (request.HasProof)
        {
            if (refreshTokens.FindProofPause(signInId) is { } pause)
            {
                // Too many proofs of this sign-in were refused: no more are read, nor audited, for a while. The browser
                // keeps its session and tries later (the draft: a 429 ends nothing).
                return TooManyRequests(pause);
            }

            if (DeviceProof.Read(request.Proof) is not { Key: null } proof || !proof.IsMeantFor(context.Request.Host.Host) || !proof.IsSignedBy(key))
            {
                refreshTokens.CountRefusedProof(signInId);
                var owner = await userManager.FindByIdAsync(device.UserId.ToString());
                await audit.WriteAsync(
                    AuditActions.SessionAnomaly,
                    device.UserId,
                    owner?.FullName,
                    "Продовження входу з доказом, якого не підписав ключ його пристрою; вхід не продовжено й не завершено",
                    CancellationToken.None);
                return Error.Validation(Texts.T("Доказ ключа пристрою не прийнято."), BindSessionHandler.InvalidCode);
            }

            proven = ProvenGeneration(proof, signInId);
        }

        var renewed = await renewal.RenewAsync(context, refreshToken, proven);
        switch (renewed.Outcome.Status)
        {
            case RefreshStatus.Refreshed:
            case RefreshStatus.ProofRequired:
                var challenge = challenges.Issue(DeviceChallengeKind.Refresh, signInId, renewed.Outcome.Generation);
                return new RenewalAnswer(renewed.Outcome.Status == RefreshStatus.Refreshed, signInId, challenge);
            case RefreshStatus.Limited:
                return TooManyRequests(renewed.Outcome.RetryAfter);
            default:
                // The sign-in is over, as anywhere else its token is presented.
                ClearSiteData.Write(context.Response);
                BearerChallenge.Write(context.Response, tokenRefused: true);
                return Ended();
        }
    }

    /// <summary>
    /// The answer of a sign-in that renews, or sends wrong proofs, too often.
    /// </summary>
    /// <param name="retryAfter">When to try again.</param>
    /// <returns>The error.</returns>
    private static Error TooManyRequests(TimeSpan retryAfter)
        => new("too_many_requests", Texts.T("Забагато запитів. Спробуйте трохи пізніше."), ErrorType.TooManyRequests) { RetryAfter = retryAfter };

    /// <summary>
    /// The answer of a sign-in that does not stand.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Ended() => new("unauthenticated", Texts.T("Увійдіть, щоб продовжити."), ErrorType.Unauthorized);

    /// <summary>
    /// The generation a proof of the right key answers for. A challenge that is over or was given for something else is no
    /// attack — the browser kept it too long — and proves nothing.
    /// </summary>
    /// <param name="proof">The proof.</param>
    /// <param name="signInId">The sign-in.</param>
    /// <returns>The generation, or <see cref="RefreshTokenStore.NoProof"/>.</returns>
    private int ProvenGeneration(DeviceProof proof, Guid signInId)
        => challenges.Read(proof.Challenge) is { Kind: DeviceChallengeKind.Refresh } challenge && challenge.FamilyId == signInId
            ? challenge.Generation
            : RefreshTokenStore.NoProof;
}
