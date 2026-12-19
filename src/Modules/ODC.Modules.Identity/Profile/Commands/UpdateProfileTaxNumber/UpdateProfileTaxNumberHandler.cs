using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;

/// <summary>
/// Saves the person's own taxpayer number under the rules of the user card (<c>UpdateUser</c>): only whoever may change
/// the account as a whole (<see cref="ProfileAccount.CanEditTaxNumber"/>), ten digits with the check digit, validated
/// only when it changes, and refused (409 <c>tax_number_taken</c>) only when an account the person may see and manage
/// holds it — a platform administrator sees every account. A new number starts unconfirmed (<see cref="User.SetTaxNumber"/>):
/// it is bound to the account by the owner's signature of the cabinet's challenge. Audited like the card's change (the
/// number itself masked). Saved through <see cref="IIdentityService.UpdateAsync(User, Func{Task{Result}})"/>: made again
/// after a lost race, and only while the sign-in of the request stands (review R1-A02).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateProfileTaxNumberHandler(MasterDbContext db, ProfileAccount account, IIdentityService identity, IAuditLogger audit)
    : IRequestHandler<UpdateProfileTaxNumberCommand, Result>
{
    /// <summary>
    /// The error code of a number another account holds (the same as the user card's).
    /// </summary>
    public const string TakenCode = "tax_number_taken";

    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateProfileTaxNumberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!account.CanEditTaxNumber)
        {
            return Error.Forbidden(Texts.T("Ваш РНОКПП вносить адміністратор кабінету у Вашу картку працівника."));
        }

        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        string? taxNumber;
        try
        {
            taxNumber = TaxNumber.Normalize(request.TaxNumber);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        // Only a change is checked (review R2-V03): the stored number never blocks the save of itself.
        if (string.Equals(taxNumber, user.TaxNumber, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        // A platform administrator sees every account, as in the user card (UserDirectory.FindVisibleTaxNumberHoldersAsync),
        // so the refusal names the account that holds the number (review R2-V03).
        var holder = taxNumber is null
            ? null
            : await db.Users.AsNoTracking().Where(u => u.TaxNumber == taxNumber && u.Id != user.Id).OrderBy(static u => u.Id).Select(static u => u.Email).FirstOrDefaultAsync(cancellationToken);
        if (holder is not null)
        {
            return Error.Conflict(
                Texts.T("Цей РНОКПП уже вказано в обліковому записі {0}: одна людина має один обліковий запис, і підпис її ключем належить лише йому.", holder),
                TakenCode);
        }

        var replaced = user.TaxNumber;
        var saved = await DomainErrors.RunGuardedAsync(() => identity.UpdateAsync(user, () =>
        {
            // The entry of an attempt that lost a race goes, the next one adds its own (review R1-Z02).
            audit.Discard();
            if (!string.Equals(user.TaxNumber, replaced, StringComparison.Ordinal))
            {
                // Another administrator changed the number meanwhile: a real conflict, as on the user card.
                return Task.FromResult<Result>(Error.Concurrency());
            }

            user.SetTaxNumber(taxNumber);
            audit.Add(AuditActions.UserUpdated, nameof(User), user.Id.ToString(), $"Змінено {user.Email} (профіль: РНОКПП)");
            return Task.FromResult(Result.Success());
        }));
        if (!saved.IsSuccess)
        {
            audit.Discard();
        }

        return saved;
    }
}
