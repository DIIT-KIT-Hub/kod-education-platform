using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.ConfirmEmail;

/// <summary>
/// Confirms the account's address with the code e-mailed to it (review R1-X01): the token must be in force, of this
/// account and of the address it holds now; the code is counted by the account's lockout before it is compared
/// (<see cref="AccountLockout"/>, like a code of the authenticator: five wrong ones lock the account for a quarter of an
/// hour, each further lock twice as long, and the owner is told), and a right one takes its count back. The address is
/// marked confirmed by one statement that holds only while the account still has that address, with a new concurrency
/// stamp, so neither a change racing it nor a stale save of another request undoes or misplaces it.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="confirmations">Reads the tokens.</param>
/// <param name="lockout">Counts the codes checked.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ConfirmEmailHandler(
    MasterDbContext db,
    ProfileAccount account,
    EmailConfirmations confirmations,
    AccountLockout lockout,
    IAuditLogger audit) : IRequestHandler<ConfirmEmailCommand, Result>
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
    /// The error code of a check refused while wrong codes lock the account.
    /// </summary>
    public const string TooManyAttemptsCode = "too_many_attempts";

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

        // Counted before it is compared (review R1-Q01): parallel requests never compare more codes than the lockout allows.
        var reservation = await lockout.ReserveAsync(user, cancellationToken);
        if (!reservation.Allowed)
        {
            return new Error(TooManyAttemptsCode, Texts.T("Забагато неправильних кодів. Спробуйте пізніше."), ErrorType.TooManyRequests);
        }

        if (!EmailConfirmations.Matches(confirmation, request.Code))
        {
            // A wrong code that locks the account tells the owner (review R1-V03).
            await lockout.NotifyAsync(user, reservation, cancellationToken);
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження адреси", cancellationToken);
            return Error.Validation(Texts.T("Код неправильний. Перевірте лист і введіть код ще раз."), CodeInvalidCode);
        }

        await lockout.ReleaseAsync(user, reservation, cancellationToken);
        var stamp = Guid.NewGuid().ToString();
        var userId = user.Id;
        var confirmed = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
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
