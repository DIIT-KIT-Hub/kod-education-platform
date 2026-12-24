using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// Binds a sign-in to the key of its browser's device. The proof answers the challenge the server gave this very sign-in when
/// it began and is signed with the key it brings, so it shows that the browser holds the key; that it is the owner's browser
/// is what the sign-in of the request says. A sign-in is bound once: a stolen cookie cannot replace the key.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="challenges">The challenges.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="signInManager">Issues the access cookie again.</param>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class BindSessionHandler(
    MasterDbContext db,
    DeviceChallenges challenges,
    IAuditLogger audit,
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : IRequestHandler<BindSessionCommand, Result<SessionInstructionsDto>>
{
    /// <summary>
    /// The error code of a refused proof.
    /// </summary>
    public const string InvalidCode = "device_binding_invalid";

    /// <summary>
    /// The attributes of the access cookie, as every answer sets them.
    /// </summary>
    private const string CookieAttributes = "Path=/; Secure; HttpOnly; SameSite=Strict";

    /// <summary>
    /// The addresses that never ask who the person is, so nothing there waits for a renewal.
    /// </summary>
    private static readonly SessionScopeRuleDto[] Outside =
    [
        new("exclude", "*", "/assets"),
        new("exclude", "*", "/lib"),
        new("exclude", "*", "/health"),
        new("exclude", "*", "/csp-reports"),
    ];

    /// <inheritdoc />
    public async Task<Result<SessionInstructionsDto>> HandleAsync(BindSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = httpContextAccessor.HttpContext!;
        if (await userManager.GetUserAsync(context.User) is not { } user)
        {
            return Error.Unauthorized();
        }

        if (DeviceProof.Read(request.Proof) is not { Key: { } key } proof
            || !proof.IsMeantFor(context.Request.Host.Host)
            || !proof.IsSignedBy(key)
            || challenges.Read(proof.Challenge) is not { Kind: DeviceChallengeKind.Registration } challenge
            || challenge.FamilyId != request.SignInId)
        {
            return Refused();
        }

        if (await BindAsync(request.SignInId, user, key) is not { } generation)
        {
            return Refused();
        }

        await signInManager.RefreshSignInAsync(user);
        DeviceHeaders.WriteChallenge(context.Response, challenges.Issue(DeviceChallengeKind.Refresh, request.SignInId, generation), request.SignInId);
        return new SessionInstructionsDto(
            DeviceHeaders.SessionIdOf(request.SignInId),
            DeviceHeaders.RefreshPath,
            new SessionScopeDto($"{context.Request.Scheme}://{context.Request.Host}", IncludeSite: false, Outside),
            [new SessionCredentialDto("cookie", JwtDefaults.AccessTokenCookie, CookieAttributes)]);
    }

    /// <summary>
    /// The answer to every refused proof: it does not tell what was wrong.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Refused()
        => Error.Validation(Texts.T("Доказ ключа пристрою не прийнято."), InvalidCode);

    /// <summary>
    /// Gives a sign-in its key and writes the audit entry in the same transaction. One statement decides: a sign-in that has a
    /// key keeps it, also when two proofs come at once.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="user">The person.</param>
    /// <param name="key">The key.</param>
    /// <returns>The generation of its refresh token, or <see langword="null"/> when nothing was bound.</returns>
    private Task<int?> BindAsync(Guid signInId, User user, DeviceKey key)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                audit.Discard();
                var now = timeProvider.GetUtcNow();
                var family = db.RefreshTokenFamilies.Where(f => f.Id == signInId && f.UserId == user.Id);
                var bound = await family
                    .Where(f => f.BoundKey == null && f.ExpiresAt > now)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(static f => f.BoundKey, key.SubjectPublicKeyInfo)
                            .SetProperty(static f => f.BoundAlgorithm, key.Algorithm)
                            .SetProperty(static f => f.BoundAt, now),
                        ct);
                if (bound == 0)
                {
                    return (int?)null;
                }

                audit.Add(AuditActions.SessionBound, nameof(User), user.Id.ToString(), "Вхід прив'язано до ключа пристрою", AuditTrail.Platform);
                await db.SaveChangesAsync(ct);
                return await family.Select(static f => f.Generation).FirstAsync(ct);
            },
            CancellationToken.None);
}
