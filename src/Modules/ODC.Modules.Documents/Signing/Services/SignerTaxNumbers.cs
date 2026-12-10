using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The taxpayer number (РНОКПП) a person signs under. A signature is the signer's only when the certificate carries the
/// number an administrator entered in the account (<see cref="DocumentSignatureVerifier"/>); without one nobody signs
/// (a name alone would let a namesake's key pass, review C1), and the person learns it before reading their key. The
/// first verified signature confirms the number for the account (<see cref="User.TaxNumberConfirmedAt"/>): an
/// administrator may type a number another organization's account already holds (they are told nothing of accounts they
/// cannot see, review R2-Q01), but only the account whose owner proved the key signs under it.
/// </summary>
/// <param name="master">The master database (the accounts).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignerTaxNumbers(MasterDbContext master, TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of "the account has no taxpayer number" (the signing window shows the message in its step).
    /// </summary>
    public const string RequiredCode = "tax_number_required";

    /// <summary>
    /// The error code of "another account signs under this number": its owner signed with it first.
    /// </summary>
    public const string TakenCode = "tax_number_taken";

    /// <summary>
    /// Reads the taxpayer number of the account, refusing the signature when there is none.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see cref="RequiredCode"/>.</returns>
    public async Task<Result<string>> RequireAsync(Guid userId, CancellationToken cancellationToken)
    {
        var taxNumber = await master.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(static u => u.TaxNumber)
            .FirstOrDefaultAsync(cancellationToken);
        if (taxNumber is { Length: > 0 })
        {
            return taxNumber;
        }

        return new Error(
            RequiredCode,
            Texts.T("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна: сервер приймає лише підпис ключем, у сертифікаті якого Ваш РНОКПП. Попросіть адміністратора кабінету внести його у Вашу картку працівника."),
            ErrorType.Forbidden);
    }

    /// <summary>
    /// Confirms the number for the account once a signature with a certificate carrying it was verified (called after
    /// the verification, before anything is stored): the key's holder proved it is theirs. Refused when another
    /// account's owner confirmed it first — only now, so nobody learns whether a number is taken without holding its
    /// key. One atomic statement, so two accounts signing at the same moment cannot both confirm it (the unique index
    /// <see cref="User.ConfirmedTaxNumberIndex"/>), and outside the change tracker (no audit entry of its own: the
    /// signature is audited). An administrator's save racing it may write the number back unconfirmed; the next
    /// signature confirms it again, and no other account can confirm it meanwhile without the key.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="taxNumber">The number the verified certificate carries (<see cref="RequireAsync"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or <see cref="TakenCode"/>.</returns>
    public async Task<Result> ConfirmAsync(Guid userId, string taxNumber, CancellationToken cancellationToken)
    {
        if (await master.Users.AsNoTracking().AnyAsync(u => u.TaxNumber == taxNumber && u.Id != userId && u.TaxNumberConfirmedAt != null, cancellationToken))
        {
            return Taken();
        }

        try
        {
            var now = timeProvider.GetUtcNow();
            await master.Users
                .Where(u => u.Id == userId && u.TaxNumber == taxNumber && u.TaxNumberConfirmedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(static u => u.TaxNumberConfirmedAt, now), cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (DatabaseErrors.ViolatesUniqueIndex(exception, User.ConfirmedTaxNumberIndex))
        {
            return Taken();
        }
    }

    /// <summary>
    /// The refusal of a signature under a number another account's owner confirmed first.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Taken() => new(
        TakenCode,
        Texts.T("Ваш РНОКПП уже підтверджено підписом в іншому обліковому записі кабінету: одна людина підписує лише з одного облікового запису. Зверніться до адміністратора всіх організацій."),
        ErrorType.Conflict);
}
