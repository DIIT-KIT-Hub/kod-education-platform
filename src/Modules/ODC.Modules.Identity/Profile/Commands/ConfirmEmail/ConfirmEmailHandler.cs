using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.ConfirmEmail;

/// <summary>
/// Confirms the account's address with the code e-mailed to it (review R1-X01): the token must be in force, of this
/// account and of the address it holds now; every code is counted before it is compared by a guard of its own
/// (<see cref="Limits"/>: a row of <c>sign_in_guards</c> keyed by the account, <see cref="GuardKey"/>), and a right one
/// takes its count back. The guard is the confirmation's alone (review R1-Y03): its wrong codes formerly counted toward
/// the lockout of the sign-in's second factor, so anyone holding a session — or a typo-prone owner — locked the owner
/// out of signing in. The address is marked confirmed by one statement that holds only while the account still has that
/// address, with a new concurrency stamp, so neither a change racing it nor a stale save of another request undoes or
/// misplaces it; it holds only while the sign-in of the request stands (review R1-A02).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="confirmations">Reads the tokens.</param>
/// <param name="guards">Counts the codes checked.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="saves">Asks whether the sign-in of the request stands.</param>
internal sealed class ConfirmEmailHandler(
    MasterDbContext db,
    ProfileAccount account,
    EmailConfirmations confirmations,
    SignInGuardStore guards,
    TimeProvider timeProvider,
    IAuditLogger audit,
    AccountSaves saves) : IRequestHandler<ConfirmEmailCommand, Result>
{
    /// <summary>
    /// The error code of a token that is not in force, not this account's or not of the address it holds now.
    /// </summary>
    public const string ConfirmationInvalidCode = "email_confirmation_invalid";

    /// <summary>
    /// The error code of a wrong code.
    /// </summary>
    public const string CodeInvalidCode = "email_code_invalid";

    /// <summary>
    /// The error code of a check refused while wrong codes lock the confirmation.
    /// </summary>
    public const string TooManyAttemptsCode = "too_many_attempts";

    /// <summary>
    /// The limits of the confirmation's guard: five wrong codes within an hour lock it for an hour, and while the
    /// failures stay at the threshold every further one locks it again (one try per lock). With at most two codes in force
    /// that is about ten chances in a million an hour of guessing.
    /// </summary>
    public static readonly SignInGuardLimits Limits = new(5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <summary>
    /// The key of an account's guard of the confirmation (its own row, never the sign-in's).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <returns>The key.</returns>
    public static string GuardKey(Guid userId) => SignInGuardStore.EmailConfirmationKey(userId);

    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmEmailCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user?.Email is not { Length: > 0 } email)
        {
            return Error.Unauthorized();
        }

        var confirmation = confirmations.Read(request.Token);
        if (confirmation is null || confirmation.UserId != user.Id || !string.Equals(confirmation.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid();
        }

        if (user.EmailConfirmed)
        {
            return Result.Success();
        }

        // Counted before it is compared (review R1-Q01): parallel requests never compare more codes than the guard allows.
        var reservation = await guards.ReserveAsync(GuardKey(user.Id), Limits, cancellationToken);
        if (!reservation.Allowed)
        {
            return new Error(TooManyAttemptsCode, Texts.T("Забагато неправильних кодів. Спробуйте пізніше."), ErrorType.TooManyRequests)
            {
                RetryAfter = reservation.LockedUntil - timeProvider.GetUtcNow(),
            };
        }

        if (!EmailConfirmations.Matches(confirmation, request.Code, timeProvider.GetUtcNow()))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження адреси", cancellationToken);
            if (reservation.Locks)
            {
                // A lock of the confirmation is audited (review R1-W04); nothing is e-mailed: the address is the unproven one.
                await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, $"Підтвердження адреси. Неправильних кодів поспіль: {reservation.Failures}, до {reservation.LockedUntil:O}", cancellationToken);
            }

            return Error.Validation(Texts.T("Код неправильний. Перевірте лист і введіть код ще раз."), CodeInvalidCode);
        }

        // Not the request's token: the code was right, a cancelled request must not leave a failure behind.
        await guards.ReleaseAsync(reservation, CancellationToken.None);
        var stamp = Guid.NewGuid().ToString();
        var userId = user.Id;
        var confirmed = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                await saves.EnsureSignInStandsAsync(userId, SignInLock.FamilyAndAccount, ct);
                var changed = await db.Users
                    .Where(u => u.Id == userId && u.Email == email && !u.EmailConfirmed)
                    .ExecuteUpdateAsync(s => s.SetProperty(static u => u.EmailConfirmed, true).SetProperty(static u => u.ConcurrencyStamp, stamp), ct);
                if (changed > 0)
                {
                    await audit.WriteAsync(AuditActions.EmailConfirmed, userId, user.FullName, email, ct);
                }

                return changed > 0;
            },
            cancellationToken);
        if (confirmed)
        {
            return Result.Success();
        }

        // Not confirmed by this call: a parallel confirmation won (fine), or the address changed meanwhile.
        var now = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(static u => new { u.Email, u.EmailConfirmed }).FirstOrDefaultAsync(cancellationToken);
        return now is { EmailConfirmed: true } && string.Equals(now.Email, email, StringComparison.Ordinal) ? Result.Success() : Invalid();
    }

    /// <summary>
    /// The refusal of a token that confirms nothing.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Invalid() => Error.Validation(
        Texts.T("Код застарів або надісланий на іншу адресу. Надішліть новий код."),
        ConfirmationInvalidCode);
}
